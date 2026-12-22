using System.Text.Json;
using System.Text.Json.Serialization;

namespace Keeper.Direct;

public record RoomChoice(string Type,int Adults,int[] Children);
public record Selection(DateOnly Arrival,DateOnly Departure,string Currency,RoomChoice[] Rooms);
public record Visitor(string Name,string Email,string Phone,string Notes="");
public record Command(string Operation,string Key,Selection? Stay=null,Visitor? Guest=null,int Version=0,string? Code=null);
public record Reply(int Status,object Data);
public static class Contract
{
    public static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=8,
        NumberHandling=JsonNumberHandling.Strict
    };
    public static readonly string[] Routes=["availability/search","quotes","holds","booking-requests",
        "booking-requests/retrieve","booking-requests/accept","bookings/retrieve","verification"];
    public static bool ValidKey(string? key)=>key is {Length:64} && key.All(Uri.IsHexDigit);
}
