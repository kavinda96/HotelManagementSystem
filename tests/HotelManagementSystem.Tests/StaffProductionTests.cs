using Microsoft.AspNetCore.Http;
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
