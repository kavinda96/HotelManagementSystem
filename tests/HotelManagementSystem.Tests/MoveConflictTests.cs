using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Pages.Reserve;
using RazorPagesMovie.Services;
using Xunit;

public class MoveConflictTests
{
    [Theory]
    [InlineData("navigate")]
    [InlineData("cors")]
    public async Task IncompleteMovePreservesReasonAndDoesNotWrite(string mode)
    {
        using var db = new RazorPagesMovieContext(new DbContextOptionsBuilder<RazorPagesMovieContext>().Options);
        var http = new DefaultHttpContext();
        http.Request.Headers["Sec-Fetch-Mode"] = mode;
        var page = new EditModel(db, new ReservationService(db))
        {
            MetadataProvider = new EmptyModelMetadataProvider(),
            PageContext = new PageContext {
                HttpContext = http,
                ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(),new ModelStateDictionary())
            }
        };
        var result = await page.OnPostMoveAsync(42, 1, 0, 8);
        if(mode=="navigate"){
            var view = Assert.IsType<PartialViewResult>(result);
            Assert.Equal(409,view.StatusCode);
            Assert.Equal("_MoveConflict",view.ViewName);
            var failure = Assert.IsType<EditModel.MoveFailure>(view.Model);
            Assert.Equal(42,failure.Booking);
            Assert.Contains("Incomplete room selection",failure.Reason);
        }else{
            Assert.Equal(409,Assert.IsType<ObjectResult>(result).StatusCode);
        }
    }
}
