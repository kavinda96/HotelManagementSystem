using Keeper.Provisioning;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using RazorPagesMovie.Models;
using Xunit;
using ZXing;
using ZXing.Common;

namespace OwnerChecks;

public class PairingTests
{
    [Fact]
    public void DecodeSyntheticPairing()
    {
        const string seed="GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        var rows=Enrolment.Modules("TEST HOTEL",seed);
        var side=rows.Length*6;
        var pixels=new byte[side*side];
        for (int i=0;i<pixels.Length;i++)
            pixels[i]=rows[i/side/6][i%side/6]?(byte)0:(byte)255;
        var reader=new BarcodeReaderGeneric();
        var result=reader.Decode(new RGBLuminanceSource(pixels,side,side,RGBLuminanceSource.BitmapFormat.Gray8));
        Assert.Equal("otpauth://totp/KEEPER:TEST%20HOTEL?secret="+seed+"&issuer=KEEPER&digits=6&period=30&algorithm=SHA1",result.Text);
    }

    [Fact]
    public async Task WeakAndMismatchedPasswordsAreExplainedWithoutEcho()
    {
        using var provider=Owner.Services("Server=(localdb)\\MSSQLLocalDB;Database=Unused");
        using var scope=provider.CreateScope();
        var users=scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var good=Guid.NewGuid().ToString("N")+"!A1z";
        var answers=new Queue<string>(new[]{"weak",good,"mismatch",good,good});
        var messages=new List<string>();
        Assert.Equal(good,await Enrolment.Password(users,new ApplicationUser(),_=>answers.Dequeue(),messages.Add));
        Assert.Contains(messages,s=>s.Contains("16 characters"));
        Assert.Contains(messages,s=>s.Contains("didn't match"));
        Assert.DoesNotContain(messages,s=>s.Contains(good) || s.Contains("weak"));
    }

    [Fact]
    public async Task InvalidCodesAreBoundedAndOperationalErrorsNeverRetry()
    {
        var inputs=new Queue<string>(new[]{"bad","1234567","000123"});
        int calls=0;
        Assert.Null(await Enrolment.Verify(_=>inputs.Dequeue(),_=>{},code=>{
            calls++;
            Assert.Equal("000123",code);
            throw new CodeRejectedException();
        }));
        Assert.Equal(1,calls);
        await Assert.ThrowsAsync<TimeoutException>(()=>Enrolment.Verify(_=>"123456",_=>{},_=>{
            calls++;
            throw new TimeoutException();
        }));
        Assert.Equal(2,calls);
    }
}
