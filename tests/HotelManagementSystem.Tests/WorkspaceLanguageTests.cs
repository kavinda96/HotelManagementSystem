using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Pages;
using Xunit;

public class WorkspaceLanguageTests
{
    [Fact]
    public async Task LanguageFormRejectsOtherPropertiesAndUnauthorizedWritesBeforeDatabaseAccess()
    {
        using var db = new RazorPagesMovieContext(new DbContextOptionsBuilder<RazorPagesMovieContext>().Options);
        var hotel = Guid.NewGuid();
        db.ActiveHotelId = hotel;
        db.Staff = new StaffStore(db);
        db.Access = StaffAccess.Manager;
        var page = new PropertySettingsModel(db);
        HotelRights Role(string name) => new(db.Staff.State,new(name,[],[]),false,DateTime.UtcNow,12);
        db.Rights = Role("Manager");
        Assert.IsType<ForbidResult>(await page.OnPostAsync(-16,"si",property:Guid.NewGuid()));
        Assert.IsType<BadRequestResult>(await page.OnPostAsync(-16,"fr",property:hotel));
        Assert.IsType<ForbidResult>(await page.OnPostAsync(1,"changed",property:hotel));
        db.Staff.State.Roles["SettingsDelegate"] = ["settings"];
        db.Rights = Role("SettingsDelegate");
        Assert.True(db.Rights.Has("settings"));
        Assert.IsType<ForbidResult>(await page.OnPostAsync(-16,"si",property:hotel));
        Assert.Equal("en",db.Staff.State.DeskLanguage);
    }

    [Fact]
    public void LanguageSurvivesDocumentReloadAndDefaultsForExistingHotels()
    {
        var saved = System.Text.Json.JsonSerializer.Serialize(new StaffDirectory {DeskLanguage="si"});
        Assert.Equal("si",System.Text.Json.JsonSerializer.Deserialize<StaffDirectory>(saved)!.DeskLanguage);
        Assert.Equal("en",System.Text.Json.JsonSerializer.Deserialize<StaffDirectory>("{}")!.DeskLanguage);
    }
}
