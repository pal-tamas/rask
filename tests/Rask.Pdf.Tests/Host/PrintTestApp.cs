using Microsoft.AspNetCore.Authorization;
using Microsoft.JSInterop;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a test app that writes its own <head>, as a hand-wired host does

namespace Rask.Pdf.Tests.Host;

public sealed partial class PrintTestApp : Component
{
    protected override Component? HeadAssets => Link.Rel("stylesheet").Href("/css/app.css");

    protected override Component? Render() => Router;

    /// <summary>A receipt for one customer, built through its chain as an app's handler builds one.</summary>
    internal static Component ReceiptFor(string customer) => Receipt.Customer(customer);

    /// <summary>rask.sh's shipping report, styled as the site draws it.</summary>
    internal static Component SiteReport() => SiteReportSheet;

    /// <summary>A kit page with its chrome and controls round a long table and an accordion, on the kit's sheet.</summary>
    internal static Component KitPage() => KitPageSheet;

    /// <summary>Three short pages, each starting on a new sheet.</summary>
    internal static Component ThreePages() =>
        Div[P["Első"], P.Style("break-before: page")["Második"], P.Style("break-before: page")["Harmadik"]];
}

[Route("/print/shipping")]
[AllowAnonymous]
public sealed partial class ShippingReportPage : Component
{
    protected override Component? Render() => Div[H1["Árvíztűrő tükörfúrógép"], P["őű ŐŰ"]];
}

[Route("/print/mine")]
[Authorize]
public sealed partial class MyReportPage(IUserProvider users) : Component
{
    protected override Component? Render() => P["Kimutatás neki: ", users.Current.Identity?.Name ?? "senki"];
}

[Route("/print/admin")]
[Authorize(Roles = "admin")]
public sealed partial class AdminReportPage : Component
{
    protected override Component? Render() => P["Csak adminoknak"];
}

[Route("/print/elsewhere")]
[AllowAnonymous]
public sealed partial class RedirectingPage : Component
{
    protected override Task OnMount()
    {
        Rask.Pdf.Tests.Routes.ShippingReportPage().Go();
        return Task.CompletedTask;
    }

    protected override Component? Render() => P["Átirányít"];
}

public sealed partial class Receipt : Component
{
    public string? Customer { get; set; }

    protected override Component? Render() => P["Nyugta: ", Customer ?? string.Empty];
}

/// <summary>A report that loads its rows in OnMount, from a gate the test holds.</summary>
[Route("/print/held")]
[AllowAnonymous]
public sealed partial class HeldReportPage(PrintGate gate) : Component
{
    private string? _rows;

    protected override async Task OnMount() => _rows = await gate.Rows();

    protected override Component? Render() => P[_rows ?? "Betöltés…"];
}

/// <summary>A report that reads its rows through a Query, from a gate the test holds.</summary>
[Route("/print/held-query")]
[AllowAnonymous]
public sealed partial class HeldQueryPage(PrintGate gate) : Component
{
    private Query<string> Rows => Query(() => gate.Rows());

    protected override Component? Render() => P[Rows.Data ?? "Betöltés…"];
}

/// <summary>A report that loads its rows, and asks the browser for something once it is painted.</summary>
[Route("/print/painted")]
[AllowAnonymous]
public sealed partial class PaintedReportPage(PrintGate gate, IJSRuntime js) : Component
{
    private string? _rows;

    protected override async Task OnMount() => _rows = await gate.Rows();

    protected override async Task OnFirstRender() => await js.InvokeVoidAsync("print");

    protected override Component? Render() => P[_rows ?? "Betöltés…"];
}
