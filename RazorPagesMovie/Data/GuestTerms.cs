namespace RazorPagesMovie.Data;

public sealed record GuestTerms(decimal Cancellation=0,decimal NoShow=0,decimal FixedLkr=0,decimal FixedUsd=0,
    int FreeDays=0,string? Welcome=null,string? Reminder=null,string? Departure=null,string? Footer=null)
{
    public ReleaseQuote Quote(bool missed,DateTime arrival,DateTime today,decimal paid,string currency)
    {
        var free=!missed && FreeDays>0 && (arrival.Date-today.Date).Days>=FreeDays;
        var percent=missed?NoShow:Cancellation;
        var fixedAmount=currency=="LKR"?FixedLkr:currency=="USD"?FixedUsd:0;
        var fee=free?0:percent>0?decimal.Round(paid*percent/100m,2,MidpointRounding.AwayFromZero):fixedAmount;
        return new(missed,currency,Math.Min(Math.Max(0,paid),fee),paid);
    }
}
public sealed record ReleaseQuote(bool Missed,string Currency,decimal Fee,decimal Paid)
{
    public decimal Refundable(decimal remaining)=>Math.Max(0,remaining-Fee);
}
