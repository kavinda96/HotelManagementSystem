namespace RazorPagesMovie.Data;

public static class OrchidRoutes
{
    public static bool Enabled(IConfiguration settings, RazorPagesMovieContext db, string? page)
    {
        bool On(string key) => string.Equals(settings[key], "true", StringComparison.OrdinalIgnoreCase);
        return db.RequiresPropertyScope && StaffPolicy.Allows(db.Access, page)
            && !On("Orchid:Classic:" + page)
            && (On("Orchid:Shell") || (page == "/Calender/CalenderView" && On("Orchid:CalendarNavigation")));
    }
}
