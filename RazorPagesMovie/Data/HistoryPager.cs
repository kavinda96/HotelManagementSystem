namespace RazorPagesMovie.Data;

public sealed class HistoryPager(IQueryCollection query)
{
    public int Size { get; } = query["pageSize"].ToString() switch { "25"=>25, "50"=>50, _=>10 };
    public int Page { get; private set; } = int.TryParse(query["pageIndex"],out var page) && page>0 ? page : 1;
    public DateTime Snapshot { get; } = long.TryParse(query["snapshot"],out var ticks)
        && ticks>0 && ticks<=DateTime.UtcNow.Ticks ? new DateTime(ticks,DateTimeKind.Utc) : DateTime.UtcNow;
    public int Total { get; private set; }
    public int Pages => Total==0 ? 0 : 1+(Total-1)/Size;
    public int Offset => (Page-1)*Size;

    public void SetTotal(int total)
    {
        Total=total;
        Page=Math.Min(Page,Math.Max(1,Pages));
    }
}
