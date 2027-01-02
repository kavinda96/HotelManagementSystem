using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

public record CaptureRoom(int Id, string Number, string State, bool Occupied, int? Bed = null)
{
    public int Version => 1;
}
public record CaptureCare(List<CaptureRoom> Rooms)
{
    public bool Manager => true;
    public bool Restricted => false;
    public bool Reservations => true;
    public string? Notice => null;
}
public record CaptureBlocks(Dictionary<int,string> Rooms)
{
    public string? Notice => null;
}

internal static class Fragments
{
    // In-memory HTML rendering. No Kestrel listener, requests, session, or data services.
    internal static async Task Write()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddControllersWithViews();
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var engine = services.GetRequiredService<IRazorViewEngine>();
        var context = new DefaultHttpContext { RequestServices = services };
        var action = new ActionContext(context, new RouteData(), new ActionDescriptor());
        async Task Render<T>(string name, T model, string? destination = null)
        {
            var view = engine.GetView(null, "/Views/" + name + ".cshtml", false).View
                ?? throw new InvalidOperationException("Run node tests/prepare-views.mjs before building.");
            var data = new ViewDataDictionary<T>(new EmptyModelMetadataProvider(), new ModelStateDictionary())
                { Model = model };
            var temp = new TempDataDictionary(context, services.GetRequiredService<ITempDataProvider>());
            using var writer = new StringWriter();
            await view.RenderAsync(new ViewContext(action, view, data, temp, writer, new HtmlHelperOptions()));
            await File.WriteAllTextAsync($"results/{destination ?? name}.html", writer.ToString());
        }
        await Render("Plan", new CapturePlan(true), "Overview");
        await Render("Plan", new CapturePlan(false), "Calendar");
        await Render("Care", new CaptureCare([
            new(101, "101", "Dirty", false), new(103, "103", "Clean", false),
            new(104, "104", "Inspected", false), new(105, "105", "Inspected", true),
            new(201, "201", "Dirty", true), new(201, "201 · Bed 1", "Inspected", true, 1),
            new(201, "201 · Bed 2", "Dirty", false, 2), new(205, "205", "Unverified", false)
        ]));
        await Render("Blocks", new CaptureBlocks(new int[] {101,102,103,104,105,201,203,205}
            .ToDictionary(x => x, x => x.ToString())));
    }
}
