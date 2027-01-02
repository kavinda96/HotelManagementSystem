using Keeper.Direct;
Directory.CreateDirectory("results");
foreach (var garden in new[]{false,true}) {
    var site = HotelSite.Starter(garden ? "Palm House" : "Cove Villa", garden) with {
        Location="South Coast, Sri Lanka", Title=garden ? "Wake up among the palms" : "A quiet escape by the sea",
        Description="Unwind in a private suite just steps from the Indian Ocean. Explore our rooms and check dates with our team.",
        Cover=garden?"/media/room.webp":"/media/coast-1920.webp", Caption="South coast",
        Rooms=[new("D","Ocean suite","A private terrace overlooking the bay.","Breakfast,Wi-Fi","/media/room.webp","Suite")]
    };
    File.WriteAllText($"results/{site.Theme}.html",site.Render(false,"example.invalid"));
}

await Fragments.Write();
