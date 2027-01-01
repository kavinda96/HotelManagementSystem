namespace RazorPagesMovie.Data;

public static class OrchidRoutes
{
    public static bool Enabled(IConfiguration settings, RazorPagesMovieContext db, string? page)
    {
        if (page is null) return false;
        bool On(string key) => string.Equals(settings[key], "true", StringComparison.OrdinalIgnoreCase);
        if(db.RequiresPropertyScope && db.Rights!=null)return db.CanVisit(page);
        return db.RequiresPropertyScope && db.CanVisit(page)
            && !On("Orchid:Classic:" + page)
            && (On("Orchid:Shell") || (page == "/Calender/CalenderView" && On("Orchid:CalendarNavigation")));
    }
}
