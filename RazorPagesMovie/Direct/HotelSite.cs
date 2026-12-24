using System.Net;
namespace Keeper.Direct;

public sealed record WebRoom(string Code,string Name,string Description,string Amenities,string Photo,string Caption,
    string LocalName="",string LocalDescription="",string LocalAmenities="",string LocalCaption="");

public sealed record HotelSite(string Theme,string Name,string Location,string Title,string Description,string Cover,
    string Caption,string Phone,string Email,List<WebRoom> Rooms,string LocalTitle="",string LocalDescription="",string LocalCaption="")
{
    public string MapAddress {get;init;}="";
    public string WhatsApp {get;init;}="";
    public string Facilities {get;init;}="";
    public string GuestInfo {get;init;}="";
    public string LocalFacilities {get;init;}="";
    public string LocalGuestInfo {get;init;}="";
    public static bool ValidWhatsApp(string number)=>number=="" ||
        (number.Length is >=9 and <=16 && number[0]=='+' && number[1]!='0' && number.Skip(1).All(char.IsAsciiDigit));

    public static HotelSite Starter(string name,bool garden)=>new(garden?"garden":"ocean",name,"Sri Lanka",
        garden?"A slower stay at Rita’s":"Stay at Hotel Blue Sky",
        "Explore the rooms and check your dates directly with our reservations team.",
        "","","","",[],"ඔබේ නවාතැන තෝරන්න","කාමර සහ දින පරීක්ෂා කරන්න.");

    static bool Photo(string url)=>url=="" || (url.Length<=650 && Uri.TryCreate(url,UriKind.Absolute,out var u)
        && u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" && u.Host=="images.unsplash.com" && u.AbsolutePath.StartsWith("/photo-"))
        || (url.Length<=240 && url.StartsWith("/media/") && !url.Contains("..") &&
            url.All(c=>char.IsAsciiLetterOrDigit(c)||"/._-".Contains(c)) &&
            new[]{".jpg",".jpeg",".webp",".avif",".png"}.Any(x=>url.EndsWith(x,StringComparison.OrdinalIgnoreCase)));
    public bool Valid()=>Theme is "garden" or "ocean" && Name.Length is >0 and <=90 &&
        MapAddress.Length<=250 && ValidWhatsApp(WhatsApp) && Facilities.Length<=400 && LocalFacilities.Length<=400 &&
        GuestInfo.Length<=1200 && LocalGuestInfo.Length<=1200 &&
        Title.Length is >0 and <=110 && Description.Length is >0 and <=600 && Location.Length<=120 &&
        LocalTitle.Length<=110 && LocalDescription.Length<=600 && LocalCaption.Length<=140 &&
        Caption.Length<=140 && Photo(Cover) && (Cover=="" || Caption.Length>0) &&
        Phone.Length<=35 && Phone.All(c=>char.IsAsciiDigit(c)||"+ ()-".Contains(c)) &&
        (Email=="" || Email.Length<=160 && System.Net.Mail.MailAddress.TryCreate(Email,out var addr) && addr.Address==Email && !Email.Any(char.IsControl)) &&
        Rooms.Count<=60 && Rooms.Select(x=>x.Code).Distinct().Count()==Rooms.Count &&
        Rooms.All(x=>x.Code.Length is >0 and <=100 && x.Name.Length is >0 and <=100 && x.Description.Length<=480 &&
          x.Amenities.Length<=240 && x.Caption.Length<=140 && Photo(x.Photo) && (x.Photo=="" || x.Caption.Length>0)
          && x.LocalName.Length<=100 && x.LocalDescription.Length<=480 && x.LocalAmenities.Length<=240 && x.LocalCaption.Length<=140);

    public static void Headers(HttpResponse response)
    {
        response.Headers.CacheControl="no-store";
        response.Headers["Referrer-Policy"]="no-referrer";
        response.Headers["X-Content-Type-Options"]="nosniff";
        response.Headers["Content-Security-Policy"]="default-src 'none'; style-src 'self'; img-src 'self' https://images.unsplash.com https://thumb.wikimedia.org; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
    }

    public string Render(bool si,string? domain=null)
    {
        static string E(string s)=>WebUtility.HtmlEncode(s);
        string L(string en,string local)=>E(si && local!=""?local:en);
        bool preview=domain==null;
        var home=preview?"/PropertySettings?tab=website&amp;preview=1":"/";
        var book=preview?"/BookingRequests?customer=true":"/booking";
        var target=preview?"&amp;":"?";
        var language=si?"si":"en";
        var cta=L("Check availability","කාමර බලන්න");
        var title=L(Title,LocalTitle);
        var intro=L(Description,LocalDescription);
        bool garden=Theme=="garden";
        var coast=Location.Contains("Hikkaduwa",StringComparison.OrdinalIgnoreCase)
            || (Location.Trim() is "Sri Lanka" or "" &&
                Name.Trim().Replace('’','\'').ToLowerInvariant() is "hotel blue sky" or "blue sky" or "rita's" or "ritas" or "rita's hotel");
        if(coast && Description=="Explore the rooms and check your dates directly with our reservations team." &&
            LocalDescription is "" or "කාමර සහ දින පරීක්ෂා කරන්න.")
            intro=garden
                ? L("Start with a slow breakfast, wander the lanes of Galle Fort and come back to Hikkaduwa for the last light on the water.","උදෑසන ආහාරයෙන් පසු ගාලු කොටුවේ වීදි දිගේ ඇවිද යන්න. සවස හිරු බැස යන අයුරු බලන්න හික්කඩුවට එන්න.")
                : L("Spend the morning by Hikkaduwa’s reef and the afternoon exploring the old streets of Galle. Leave the evening open for a walk along the sand.","උදෑසන හික්කඩුවේ කොරල් පරය අසලත් දහවල ගාලු කොටුවේ පැරණි වීදිවලත් ගත කරන්න. සවස වෙරළ දිගේ ඇවිදින්න.");
        var guide=coast?$"""
        <section id="coast">
          <div class="lead"><small>{L("A day on the south coast","දකුණු වෙරළේ දවසක්")}</small>
          <h2>{L("Hikkaduwa to Galle Fort","හික්කඩුවේ සිට ගාලු කොටුවට")}</h2>
          <p>{L("Follow the coast south from Hikkaduwa. Spend the cooler hours by the sea, pause for a rice and curry lunch, then head into the old town on foot.","හික්කඩුවෙන් දකුණට වෙරළ දිගේ යන්න. උදෑසන මුහුද අසල ගත කර දහවල බත් හා ව්‍යංජන රස විඳ පැරණි නගරය පා ගමනින් බලන්න.")}</p></div>
          <div class="coast-grid">
            <a href="https://commons.wikimedia.org/wiki/File:Hikkaduwa_beach_beauty.jpg"><img loading="lazy" src="https://thumb.wikimedia.org/wikipedia/commons/thumb/6/68/Hikkaduwa_beach_beauty.jpg/960px-Hikkaduwa_beach_beauty.jpg" alt="{L("Hikkaduwa Beach","හික්කඩුව වෙරළ")}"><span>{L("Hikkaduwa Beach","හික්කඩුව වෙරළ")}</span></a>
            <a href="https://commons.wikimedia.org/wiki/File:Hikkaduwa_under_water.jpg"><img loading="lazy" src="https://thumb.wikimedia.org/wikipedia/commons/thumb/2/22/Hikkaduwa_under_water.jpg/960px-Hikkaduwa_under_water.jpg" alt="{L("Hikkaduwa reef","හික්කඩුව කොරල් පරය")}"><span>{L("Hikkaduwa reef","හික්කඩුව කොරල් පරය")}</span></a>
            <a href="https://commons.wikimedia.org/wiki/File:Drone-view-thiranagama-beach-narigama.jpg"><img loading="lazy" src="https://thumb.wikimedia.org/wikipedia/commons/thumb/b/bc/Drone-view-thiranagama-beach-narigama.jpg/960px-Drone-view-thiranagama-beach-narigama.jpg" alt="{L("Narigama Beach","නාරිගම වෙරළ")}"><span>{L("Narigama Beach","නාරිගම වෙරළ")}</span></a>
            <a href="https://commons.wikimedia.org/wiki/File:Galle_Fort_wall_and_lighthouse.jpg"><img loading="lazy" src="https://thumb.wikimedia.org/wikipedia/commons/thumb/7/78/Galle_Fort_wall_and_lighthouse.jpg/960px-Galle_Fort_wall_and_lighthouse.jpg" alt="{L("Galle Fort","ගාලු කොටුව")}"><span>{L("Galle Fort","ගාලු කොටුව")}</span></a>
          </div>
          <details class="credits"><summary>{L("Photo credits","ඡායාරූප හිමිකම්")}</summary>
          <p>Wikimedia Commons · Hikkaduwa Beach — Dinusha Chathuranga · Reef — Janindu wijesoorya · Galle Fort — Jan Kranendonk (<a href="https://www.jankranendonk.nl/">portfolio</a>) · <a href="https://creativecommons.org/licenses/by-sa/4.0/">CC BY-SA 4.0</a>. Narigama — Mapstero · <a href="https://creativecommons.org/publicdomain/zero/1.0/">CC0</a>. Images cropped to fit. Select a photo for its source.</p></details>
          <div class="spread">
          <svg class="print" aria-hidden="true" viewBox="0 0 420 520">
            <rect width="420" height="520" fill="#eedec2"/><circle cx="156" cy="202" r="84" fill="#df8054"/>
            <path fill="#83b2ac" d="M0 291H420V520H0z"/>
            <path fill="#34787a" d="M0 369Q70 346 200 363T420 340V520H0Z"/>
            <path fill="#164955" d="M0 430Q90 407 190 420T420 398V520H0Z"/>
            <g stroke="#fff1cb" stroke-width="3" fill="none"><path d="M0 304h190m-130 12h92m-42 12h84m-134 50h60m-120 65h194m-120 16h76m90 20h180"/></g>
            <path fill="#153f42" d="M109 351l54-20 17-36 53-13 187-30v160l-62-28-44 7-58-33z"/>
            <path fill="#fef2d9" d="M234 300l15-170h34l16 170z"/><path fill="#bda988" d="M269 130h14l16 170h-24z"/>
            <path fill="#133d44" d="M240 123h52v9h-52zM249 123V96l17-16 17 16v27zM262 161h7v14h-7zM261 211h9v15h-9zM259 267h13v33h-13z"/>
            <path fill="#ffce80" d="M255 101h9v17h-9zM268 101h9v17h-9z"/>
            <path stroke="#153f42" fill="none" stroke-width="3" d="M52 125q12-4 20 6 6-14 19-14m16-28q8-2 15 6 6-10 17-10"/>
            <path fill="#153f42" d="M372 300q-4-88-29-120-27 4-43 28 1-29 35-35-13-12-40-9 18-21 44 0-2-32 40-37-21 13-28 38 44-24 66 15-33-16-62-4 35 6 37 41-17-25-39-32 24 38 32 115z"/>
          </svg>
          <div class="route">
          <small>{L("01   Morning","01   උදෑසන")}</small><h3>{L("Hikkaduwa reef","හික්කඩුව කොරල් පරය")}</h3>
          <p>{L("Ask a local guide about visibility and currents before snorkelling. On a calm day, look for flashes of colour among the coral. Give turtles plenty of space and leave the reef untouched.","දියට බැසීමට පෙර දියවැල් සහ ජලයේ පැහැදිලි බව ගැන මඟ පෙන්වන්නෙකුගෙන් විමසන්න. කැස්බෑවන්ට ඉඩ දෙන්න. කොරල් පර ස්පර්ශ නොකරන්න.")}</p>
          <small>{L("02   Midday","02   දහවල")}</small><h3>{L("Narigama Beach","නාරිගම වෙරළ")}</h3>
          <p>{L("Watch the surfers from the wide stretch of sand at Narigama. Stop for a fresh king coconut, then try a local lunch with dhal, coconut sambol and the catch of the day.","නාරිගම වෙරළේ සිට රළ මත ලිස්සා යන අය බලන්න. තැඹිලි පානයක් රස විඳ පරිප්පු, පොල් සම්බෝල හා නැවුම් මාළු සමඟ බත් කන්න.")}</p>
          <small>{L("03   Late afternoon","03   සවස් යාමය")}</small><h3>{L("Galle Old Town","පැරණි ගාලු නගරය")}</h3>
          <p>{L("Walk from the clock tower through the fort’s shaded lanes. Look for Dutch-era verandas along Church Street, then follow the ramparts past the lighthouse towards Flag Rock for sunset.","ඔරලෝසු කණුවේ සිට පල්ලිය වීදියේ ලන්දේසි යුගයේ ආලින්ද පසු කර යන්න. හිරු බැස යන වේලාවට ප්‍රදීපාගාරය අසලින් කොටු බැම්ම දිගේ කොඩි ගල වෙත යන්න.")}</p>
          <a class="more" href="https://whc.unesco.org/en/list/451/">{L("Explore Galle’s history with UNESCO","යුනෙස්කෝ වෙතින් ගාල්ලේ ඉතිහාසය කියවන්න")} ↗</a>
          </div></div>
        </section>
        """:"";
        string[] samples=garden
            ? ["https://images.unsplash.com/photo-1520250497591-112f2f40a3f4?w=1000&q=85","https://images.unsplash.com/photo-1611892440504-42a792e24d32?w=1000&q=85","https://images.unsplash.com/photo-1582719478250-c89cae4dc85b?w=1000&q=85","https://images.unsplash.com/photo-1566073771259-6a8506099945?w=1920&q=85"]
            : ["https://images.unsplash.com/photo-1571896349842-33c89424de2d?w=1920&q=85","https://images.unsplash.com/photo-1618773928121-c32242e63f39?w=1000&q=85","https://images.unsplash.com/photo-1540518614846-7eded433c457?w=1000&q=85","https://images.unsplash.com/photo-1540541338287-41700207dee6?w=1000&q=85"];
        string sampleLabel=L("Sample photo","ආදර්ශ ඡායාරූපය");
        string Image(string photo,string caption,int index,bool cover=false)
        {
            bool sample=photo=="";
            if(sample && !preview) return "";
            var src=sample?samples[index]:photo;
            var load=cover?"fetchpriority='high'":"loading='lazy'";
            return $"<img {load} src='{E(src)}' alt='{(sample?sampleLabel:caption)}'>"
                +(sample?$"<span class='sample'>{sampleLabel}</span>":"");
        }
        var cards=string.Join("",Rooms.Select((r,i)=>$"""
        <article>
        <div class="picture">{(preview||r.Photo!=""?$"<a href='#photo{i}'>{Image(r.Photo,L(r.Caption,r.LocalCaption),1+i%2)}</a>":"")}</div>
        <div class="copy"><small>{(i+1):00} / {Rooms.Count:00}</small>
        <h3>{L(r.Name,r.LocalName)}</h3><p>{L(r.Description,r.LocalDescription)}</p>
        <ul>{string.Join("",(si && r.LocalAmenities!=""?r.LocalAmenities:r.Amenities).Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Select(a=>$"<li>{E(a)}</li>"))}</ul>
        <a class="more" href="{book}{target}room={Uri.EscapeDataString(r.Code)}">{cta} ↗</a></div>
        </article>
        """));
        var gallery=string.Join("",Rooms.Select((r,i)=>!preview && r.Photo==""?"":$"""
        <figure id="photo{i}">{Image(r.Photo,L(r.Caption,r.LocalCaption),1+i%2)}<figcaption>{L(r.Name,r.LocalName)}</figcaption></figure>
        """));
        if(preview && Rooms.Count==0 && Cover=="")
            gallery=string.Join("",Enumerable.Range(1,3).Select(i=>$"<figure>{Image("","",i)}</figure>"));
        var list=(si && LocalFacilities!=""?LocalFacilities:Facilities)
            .Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var features=string.Concat(list.Select(x=>$"<li>{E(x)}</li>"));
        var notes=L(GuestInfo,LocalGuestInfo);
        var directions=MapAddress==""?"":$"""
            <a class="more" target="_blank" rel="noopener noreferrer" href="https://www.google.com/maps/search/?api=1&amp;query={Uri.EscapeDataString(MapAddress)}">{L("Directions on Google Maps","Google Maps මාර්ගය")} ↗</a>
            """;
        var chat=WhatsApp==""?"":$"""
            <a class="more" target="_blank" rel="noopener noreferrer" href="https://wa.me/{WhatsApp[1..]}">{L("Chat on WhatsApp","WhatsApp ඔස්සේ අමතන්න")} ↗</a>
            """;
        var info=features+notes+directions+chat==""?"":$"""
        <section class="visit">
          <div><small>{L("At the hotel","හෝටලයේදී")}</small>
          <h2>{L("Before you arrive","ඔබ පැමිණීමට පෙර")}</h2>
          <ul>{features}</ul></div>
          <div><p class="notes">{notes}</p><address>{E(MapAddress)}</address>
          <div class="connections">{directions}{chat}</div></div>
        </section>
        """;
        var canonical=$"https://{domain}/{(si?"?lang=si":"")}";
        var share=Cover.StartsWith("/media/",StringComparison.Ordinal)?$"https://{domain}{Cover}":Cover;
        var social=share==""?"":$"""
        <meta property="og:image" content="{E(share)}"><meta property="og:image:alt" content="{L(Caption,LocalCaption)}">
        <meta name="twitter:card" content="summary_large_image">
        """;
        var seo=preview?"<meta name=\"robots\" content=\"noindex,nofollow\">":$"""
        <link rel="canonical" href="https://{E(domain!)}/{(si?"?lang=si":"")}">
        <link rel="alternate" hreflang="si" href="https://{E(domain!)}/?lang=si">
        <link rel="alternate" hreflang="en" href="https://{E(domain!)}/">
        <meta property="og:url" content="{E(canonical)}"><meta property="og:type" content="website">
        <meta property="og:site_name" content="{E(Name)}">{social}
        <link rel="alternate" hreflang="x-default" href="https://{E(domain!)}/">
        <meta property="og:title" content="{E(Name)} · {title}"><meta property="og:description" content="{intro}">
        """;
        return $"""
        <!doctype html><html lang="{language}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <title>{E(Name)} · {title}</title><meta name="description" content="{intro}">{seo}
        <link rel="stylesheet" href="/guest/site.css"></head><body class="{E(Theme)}" itemscope itemtype="https://schema.org/Hotel">
        {(preview?"<aside>Owner preview · Local booking requests can create real records and send email.</aside>":"")}
        <div class="mast">{Image(Cover,L(Caption,LocalCaption),0,true)}
        <header><strong><svg width="38" height="35" viewBox="0 0 40 36" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M6 21a14 14 0 0 1 28 0M1 22q10 -5 19 0t19 0M1 28q10 -5 19 0t19 0M20 1v4M4 6l4 4M36 6l-4 4"/></svg>{E(Name)}</strong><nav><a href="#rooms">{L("Rooms","කාමර")}</a>{(gallery==""?"":$"<a href='#gallery'>{L("Gallery","ඡායාරූප")}</a>")}{(coast?$"<a href='#coast'>{L("Local guide","සංචාරක මඟපෙන්වීම")}</a>":"")}<a href="#contact">{L("Contact","අමතන්න")}</a>
        <a href="{home}{target}lang={(si?"en":"si")}">{(si?"English":"සිංහල")}</a></nav></header>
        <section class="hero"><div><small>{(coast?L("Hikkaduwa · Sri Lanka","හික්කඩුව · ශ්‍රී ලංකාව"):E(Location))}</small><h1>{title}</h1><p itemprop="description">{intro}</p>
        <a class="cta" href="{book}">{cta} ↗</a>{(coast?$"<a class='explore' href='#coast'>{L("Discover the coast","වෙරළ ගවේෂණය කරන්න")} ↓</a>":"")}</div>
        </section></div><main>
        <section id="rooms"><small>{L("Accommodation","නවාතැන්")}</small><h2>{L("Find your room","ඔබේ කාමරය තෝරන්න")}</h2>
        <div class="cards">{cards}</div><p>{L("Select dates and guests to see current prices and booking terms.","මිල සහ වෙන්කිරීමේ කොන්දේසි බැලීමට දින සහ අමුත්තන් තෝරන්න.")}</p>
        <a class="more" href="{book}">{cta} ↗</a></section>
        {(gallery==""?"":$"<section id='gallery'><h2>{L("Gallery","ඡායාරූප")}</h2><div class=\"gallery\">{gallery}</div></section>")}
        {info}
        {guide}
        <section class="end"><small>{E(Name)}</small><h2>{L("Plan your stay","ඔබේ නවාතැන සැලසුම් කරන්න")}</h2>
        <p>{L("Choose your dates and tell us who’s travelling. You can review room options, prices and booking conditions before you submit your details.","දින සහ අමුත්තන් ගණන තෝරන්න. විස්තර යැවීමට පෙර කාමර, මිල ගණන් සහ කොන්දේසි බලන්න.")}</p>
        <a class="cta" href="{book}">{cta} ↗</a></section>
        </main><footer id="contact"><strong itemprop="name">{E(Name)}</strong><span>{E(Location)}</span><a itemprop="telephone" href="tel:{Uri.EscapeDataString(Phone)}">{E(Phone)}</a>
        <a itemprop="email" href="mailto:{Uri.EscapeDataString(Email)}">{E(Email)}</a></footer>
        <a class="mobile-book" href="{book}">{cta} ↗</a></body></html>
        """;
    }
}
