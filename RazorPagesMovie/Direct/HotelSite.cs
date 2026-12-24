using System.Net;
namespace Keeper.Direct;

public sealed record WebRoom(string Code,string Name,string Description,string Amenities,string Photo,string Caption,
    string LocalName="",string LocalDescription="",string LocalAmenities="",string LocalCaption="");

public sealed record HotelSite(string Theme,string Name,string Location,string Title,string Description,string Cover,
    string Caption,string Phone,string Email,List<WebRoom> Rooms,string LocalTitle="",string LocalDescription="",string LocalCaption="")
{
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
        response.Headers["Content-Security-Policy"]="default-src 'none'; style-src 'self'; img-src 'self' https://images.unsplash.com; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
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
        var seo=preview?"<meta name=\"robots\" content=\"noindex,nofollow\">":$"""
        <link rel="canonical" href="https://{E(domain!)}/{(si?"?lang=si":"")}">
        <link rel="alternate" hreflang="si" href="https://{E(domain!)}/?lang=si">
        <link rel="alternate" hreflang="en" href="https://{E(domain!)}/">
        <meta property="og:title" content="{E(Name)} · {title}"><meta property="og:description" content="{intro}">
        """;
        return $"""
        <!doctype html><html lang="{language}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <title>{E(Name)} · {title}</title><meta name="description" content="{intro}">{seo}
        <link rel="stylesheet" href="/guest/site.css"></head><body class="{E(Theme)}">
        {(preview?"<aside>Owner preview · Local booking requests can create real records and send email.</aside>":"")}
        <div class="mast">{Image(Cover,L(Caption,LocalCaption),0,true)}
        <header><strong><svg width="38" height="35" viewBox="0 0 40 36" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M6 21a14 14 0 0 1 28 0M1 22q10 -5 19 0t19 0M1 28q10 -5 19 0t19 0M20 1v4M4 6l4 4M36 6l-4 4"/></svg>{E(Name)}</strong><nav><a href="#rooms">{L("Rooms","කාමර")}</a>{(gallery==""?"":$"<a href='#gallery'>{L("Gallery","ඡායාරූප")}</a>")}<a href="#contact">{L("Contact","අමතන්න")}</a>
        <a href="{home}{target}lang={(si?"en":"si")}">{(si?"English":"සිංහල")}</a></nav></header>
        <section class="hero"><div><small>{E(Location)}</small><h1>{title}</h1><p>{intro}</p>
        <a class="cta" href="{book}">{cta} ↗</a></div>
        </section></div><main>
        <section id="rooms"><small>{L("Accommodation","නවාතැන්")}</small><h2>{L("Find your room","ඔබේ කාමරය තෝරන්න")}</h2>
        <div class="cards">{cards}</div><p>{L("Select dates and guests to see current prices and booking terms.","මිල සහ වෙන්කිරීමේ කොන්දේසි බැලීමට දින සහ අමුත්තන් තෝරන්න.")}</p>
        <a class="more" href="{book}">{cta} ↗</a></section>
        {(gallery==""?"":$"<section id='gallery'><h2>{L("Gallery","ඡායාරූප")}</h2><div class=\"gallery\">{gallery}</div></section>")}
        </main><footer id="contact"><strong>{E(Name)}</strong><span>{E(Location)}</span><a href="tel:{Uri.EscapeDataString(Phone)}">{E(Phone)}</a>
        <a href="mailto:{Uri.EscapeDataString(Email)}">{E(Email)}</a></footer></body></html>
        """;
    }
}
