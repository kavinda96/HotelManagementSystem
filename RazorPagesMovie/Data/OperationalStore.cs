using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace RazorPagesMovie.Data;

// Post-commit interceptors may still have a completed transaction attached to EF.
internal static class OperationalStore
{
    internal static SqlConnection Connect(RazorPagesMovieContext db)
    {
        var connection=(SqlConnection)((ICloneable)db.Database.GetDbConnection()).Clone();
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }
}
