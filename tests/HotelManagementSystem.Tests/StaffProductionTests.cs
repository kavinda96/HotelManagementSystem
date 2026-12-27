using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using RazorPagesMovie.Services;
using Xunit;

public sealed class StaffProductionTests
{
    static IConfiguration Settings()=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
        ["PropertyScope:ReservationsEnabled"]="true",["Production:StaffEnabled"]="true",
        ["Production:SqlServer"]="keeper-test",["Production:Database"]="KeeperFixture",
        ["AllowedHosts"]="staff.example.invalid",["EmailSettings:Enabled"]="false",
        ["ConnectionStrings:RazorPagesMovieContext"]="Server=unused;TrustServerCertificate=true"
    }).Build();

    [Fact] public async Task ProductionRequiresTrustedHttpsBeforeHandlingStaffRequests(){
        var http=new DefaultHttpContext();
        bool handled=false;
        Task Next(HttpContext c){handled=true;return Task.CompletedTask;}
        http.Request.Scheme="http";
        http.Request.Headers["X-Forwarded-Proto"]="https";
        await StaffProduction.RequireHttps(http,Next);
        Assert.False(handled);
        Assert.Equal(400,http.Response.StatusCode);
        http.Request.Scheme="https";
        await StaffProduction.RequireHttps(http,Next);
        Assert.True(handled);
    }

    [Fact] public async Task ProtectedDataSurvivesStaffHostRestart(){
        var folder=Directory.CreateTempSubdirectory("keeper-keys-");
        try{
            using var rsa=RSA.Create(2048);
            var request=new CertificateRequest("CN=keeper.invalid",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            using var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddDays(1));
            var file=Path.Combine(folder.FullName,"fixture.pfx");
            var password=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            File.WriteAllBytes(file,cert.Export(X509ContentType.Pfx,password));
            var keys=folder.CreateSubdirectory("keys");
            async Task<string> Cycle(string? payload){
                var builder=WebApplication.CreateBuilder();
                builder.Configuration["Production:Database"]="Synthetic";
                builder.Configuration["Production:CertificatePath"]=file;
                builder.Configuration["Production:CertificatePassword"]=password;
                builder.Configuration["Production:KeyDirectory"]=keys.FullName;
                StaffProduction.Configure(builder);
                await using var host=builder.Build();
                var protector=host.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("fixture");
                return payload==null?protector.Protect("sample"):protector.Unprotect(payload);
            }
            var token=await Cycle(null);
            Assert.Contains("encryptedSecret",File.ReadAllText(Assert.Single(keys.GetFiles("key-*.xml")).FullName));
            Assert.Equal("sample",await Cycle(token));
        }finally{folder.Delete(true);}
    }

    [Fact] public void ReadinessDetectsStalledJobsAndHonorsPause(){
        var config=Settings();
        var now=DateTimeOffset.UtcNow;
        var beats=new Dictionary<string,DateTimeOffset>();
        Assert.True(StaffProduction.Current(config,now,beats));
        config["Production:WorkersEnabled"]="true";
        Assert.False(StaffProduction.Current(config,now,beats));
        beats[nameof(ExpenseWorker)]=beats[nameof(NightAuditWorker)]=now;
        Assert.True(StaffProduction.Current(config,now,beats));
        Assert.False(StaffProduction.Current(config,now.AddMinutes(6),beats));
        config["EmailSettings:Enabled"]="true";
        Assert.False(StaffProduction.Current(config,now,beats));
        beats[nameof(MailWorker)]=now;
        Assert.True(StaffProduction.Current(config,now,beats));
    }

    [Fact] public void ManagedIdentityAndVerifiedTls(){
        var sql=new SqlConnectionStringBuilder(StaffProduction.Connection(Settings()));
        Assert.Equal("tcp:keeper-test.database.windows.net,1433",sql.DataSource);
        Assert.Equal(SqlAuthenticationMethod.ActiveDirectoryManagedIdentity,sql.Authentication);
        Assert.False(sql.TrustServerCertificate);
        Assert.Equal(SqlConnectionEncryptOption.Mandatory,sql.Encrypt);
        Assert.Empty(sql.Password);
    }

    [Theory]
    [InlineData("Production:StaffEnabled","false")]
    [InlineData("PropertyScope:ReservationsEnabled","false")]
    [InlineData("EmailSettings:Enabled",null)]
    [InlineData("AllowedHosts","*")]
    [InlineData("FORWARDEDHEADERS_ENABLED","true")]
    [InlineData("ASPNETCORE_FORWARDEDHEADERS_ENABLED","true")]
    [InlineData("Production:Database","HotelBlueSkyDev")]
    [InlineData("Production:Database","master")]
    [InlineData("Production:SqlServer","localhost,1433")]
    [InlineData("Direct:Simulator","true")]
    [InlineData("Direct:Dispatcher","true")]
    [InlineData("DevelopmentSetup:Enabled","true")]
    [InlineData("Finance:BlueSkyLocal","true")]
    [InlineData("Finance:AllowOpening","true")]
    public void RejectUnsafeConfiguration(string key,string? value){
        var config=Settings();
        config[key]=value;
        Assert.Throws<InvalidOperationException>(()=>StaffProduction.Connection(config));
    }

    [Theory]
    [InlineData("POST","/Identity/Account/Login",true)]
    [InlineData("POST","/join",true)]
    [InlineData("GET","/Join",false)]
    [InlineData("POST","/Billing",false)]
    public void LimitIdentityWritesOnly(string method,string path,bool expected){
        var request=new DefaultHttpContext().Request;
        request.Method=method;
        request.Path=path;
        Assert.Equal(expected,StaffProduction.SensitivePost(request));
    }
}
