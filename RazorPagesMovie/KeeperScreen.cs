using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace RazorPagesMovie;

// Leave API clients, downloads and background fetches on their existing contracts.
internal sealed class KeeperScreen : IAlwaysRunResultFilter
{
    public static bool IsDocument(HttpRequest request) =>
        request.Headers["Sec-Fetch-Mode"] == "navigate" ||
        (!request.Headers.ContainsKey("Sec-Fetch-Mode") &&
         request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase));

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (!IsDocument(context.HttpContext.Request)) return;
        var code = context.Result switch
        {
            ObjectResult { Value: string } value => value.StatusCode,
            ContentResult value => value.StatusCode,
            _ => null
        };
        if (code is >= 400)
            context.Result = new StatusCodeResult(code.Value);
    }

    public void OnResultExecuted(ResultExecutedContext context) { }

    public static async Task Write(HttpContext http, int status, bool joining = false)
    {
        var response = http.Response;
        response.StatusCode = status;
        response.Headers.CacheControl = "no-store";
        if (!IsDocument(http.Request)) return;
        response.ContentType = "text/html; charset=utf-8";
        await response.WriteAsync(Render(http, status, joining));
    }

    public static string Render(HttpContext http, int status, bool joining = false)
    {
        var (title, detail) = joining
            ? ("You’re already signed in", "Sign out or open a private browser window to activate a different staff account.")
            : status switch
            {
                400 or 422 => ("Check your details", "Go back and review the form. If it was open for a while, refresh it first."),
                401 => ("Please sign in again", "Your session may have expired."),
                403 => ("Access denied", "Ask your hotel owner to check your permissions for this page."),
                404 => ("Page unavailable", "This link may be outdated or the record is no longer available."),
                409 => ("The record has changed", "Open the latest version and review it before saving again."),
                429 => ("Please wait a moment", "There have been too many requests. Try again shortly."),
                _ => ("We couldn’t complete your request", "Return to your workspace and check the latest record before trying again. If this continues, share the reference below with support.")
            };
        var reference = HtmlEncoder.Default.Encode(http.TraceIdentifier);
        var home = HtmlEncoder.Default.Encode(http.Request.PathBase + "/Homepage");
        return $$"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{title}} · KEEPER</title>
            <script>try{const saved=localStorage.getItem('keeper.shell.dark');if(saved!==null)document.documentElement.dataset.dark=saved}catch{}</script>
            <style>
            :root{--bg:#f6f5fa;--card:white;--ink:#272443;--accent:#6736b0}
            @media(prefers-color-scheme:dark){:root:not([data-dark=false]){--bg:#171424;--card:#242036;--ink:#faf7ff;--accent:#d2b2ff} }
            :root[data-dark=true]{--bg:#171424;--card:#242036;--ink:#faf7ff;--accent:#d2b2ff}
            body{margin:0;min-height:100vh;display:grid;place-items:center;background:var(--bg);color:var(--ink);font:1rem/1.55 system-ui}
            main{max-width:30rem;background:var(--card);padding:clamp(1.4rem,5vw,3rem);margin:1rem;border-radius:20px;overflow-wrap:anywhere}
            b{letter-spacing:.18em;color:var(--accent)}h1{font-size:1.6rem;line-height:1.2}
            a{display:inline-block;background:var(--accent);color:var(--card);border-radius:10px;padding:.7rem 1rem;text-decoration:none;font-weight:600}
            small{display:block;margin-top:1.5rem}
            </style></head><body><main><b>KEEPER</b><h1>{{title}}</h1><p>{{detail}}</p>
            <a href="{{home}}">Return to workspace</a>
            <small>Reference {{reference}}</small></main></body></html>
            """;
    }
}
