using Microsoft.AspNetCore.Http;
using RazorPagesMovie.Data;
using Xunit;

namespace HotelManagementSystem.Tests;

public class HistoryPagerTests
{
    [Theory]
    [InlineData(0,1,10,1,0,0)]
    [InlineData(101,5,25,5,5,100)]
    [InlineData(100,99,50,2,2,50)]
    [InlineData(10,-1,500,1,1,0)]
    public void BoundsAndSizes(int count,int index,int size,int page,int pages,int offset)
    {
        var request=new DefaultHttpContext().Request;
        request.QueryString=new QueryString($"?pageIndex={index}&pageSize={size}");
        var pager=new HistoryPager(request.Query);
        pager.SetTotal(count);
        Assert.Equal((page,pages,offset),(pager.Page,pager.Pages,pager.Offset));
    }
}
