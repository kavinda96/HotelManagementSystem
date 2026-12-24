using System.Net;
using System.Text.Json;
using System.Security.Cryptography;

namespace RazorPagesMovie.Data;

public sealed record WebsiteDomain(string Host,string Token,DateTime? CheckedUtc=null,bool Verified=false,bool? Https=null)
{
    public string Record => "_keeper."+Host;
    public static string? Normalize(string? input)
    {
        var host=input?.Trim().ToLowerInvariant();
        if(string.IsNullOrEmpty(host)||host.Length>245||!host.Contains('.')||
            Uri.CheckHostName(host)!=UriHostNameType.Dns||
            host.Split('.').Any(x=>x.Length is 0 or >63 || x.StartsWith('-')||x.EndsWith('-')||
                x.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-'))||
            !host.Split('.').Last().Any(char.IsAsciiLetter))return null;
        return host;
    }

    public static WebsiteDomain Create(string host)=>new(host,"keeper="+Convert.ToHexString(RandomNumberGenerator.GetBytes(24)));
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
        {Timeout=TimeSpan.FromSeconds(6),MaxResponseContentBufferSize=65536};

    public bool Matches(JsonElement dns)
    {
        if(dns.GetProperty("Status").GetInt32()!=0||!dns.TryGetProperty("Answer",out var answers))return false;
        return answers.EnumerateArray().Any(a=>a.GetProperty("type").GetInt32()==16 &&
            string.Equals(a.GetProperty("name").GetString()?.TrimEnd('.'),Record,StringComparison.OrdinalIgnoreCase)&&
            a.GetProperty("data").GetString()?.Trim('"')==Token);
    }

    public async Task<WebsiteDomain> Check(string? trustedHost,CancellationToken ct)
    {
        using var query=new HttpRequestMessage(HttpMethod.Get,"https://cloudflare-dns.com/dns-query?type=TXT&name="+Uri.EscapeDataString(Record));
        query.Headers.Accept.ParseAdd("application/dns-json");
        using var response=await Client.SendAsync(query,ct);
        response.EnsureSuccessStatusCode();
        using var dns=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var verified=Matches(dns.RootElement);
        bool? tls=null;
        // Only the deployment operator can choose an outbound HTTPS destination.
        if(verified && Normalize(trustedHost)==Host)
        {
            try{
                using var head=new HttpRequestMessage(HttpMethod.Head,new UriBuilder("https",Host,443).Uri);
                using var result=await Client.SendAsync(head,ct);
                tls=true; // Receiving any HTTP response proves the TLS handshake only.
            }catch(HttpRequestException){tls=false;}
            catch(TaskCanceledException) when(!ct.IsCancellationRequested){tls=false;}
        }
        return this with {CheckedUtc=DateTime.UtcNow,Verified=verified,Https=tls};
    }
}
