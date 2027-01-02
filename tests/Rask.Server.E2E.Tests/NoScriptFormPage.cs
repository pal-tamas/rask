using System.Globalization;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>What <see cref="NoScriptFormPage" /> has saved.</summary>
public sealed class NoScriptOrders
{
    /// <summary>Each saved order, as one line.</summary>
    public List<string> Saved { get; } = [];
}

/// <summary>A form of the kit's with every field a browser can fill by itself.</summary>
[Route("/no-script-form")]
public sealed partial class NoScriptFormPage(NoScriptOrders orders) : Component
{
    private readonly Order _order = new();

    /// <inheritdoc />
    protected override string? HtmlLang => "en";

    /// <inheritdoc />
    protected override Component? Render() => [
        Main[
            H1["A new order"],
            Form.Model(_order).OnSubmit(Save)[
                Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _order.Name).Id("name").Validate(static name => name.Length > 0 ? [] : ["A name is needed."]), Ui.FieldError],
                Ui.Field[Ui.FieldLabel["Pieces"], Ui.Input.Bind(() => _order.Pieces).Id("pieces"), Ui.FieldError],
                Ui.Field[Ui.FieldLabel["Price"], Ui.Input.Bind(() => _order.Price).Id("price"), Ui.FieldError],
                Ui.Field[Ui.FieldLabel["Size"], Ui.NativeSelect.Bind(() => _order.Size).Id("size")],
                Ui.Field[Ui.FieldLabel["Notes"], Ui.Textarea.Bind(() => _order.Notes).Id("notes")],
                Ui.Field[Ui.FieldLabel["Password"], Ui.Input.Bind(() => _order.Password).Type(InputType.Password).Id("password")],
                Ui.Button.Submit.Id("save")["Save"]],
            P.Id("count")[orders.Saved.Count]],
        Ui.Toaster,
    ];

    private void Save(Order order)
    {
        if (order.Name is "refused")
        {
            throw new InvalidOperationException("the store is away");
        }

        if (order.Name is "half")
        {
            Toast.Success("The price is kept.");
            Toast.Error("The warehouse doesn't answer.");
            throw new OperationCanceledException();
        }

        orders.Saved.Add(string.Create(CultureInfo.InvariantCulture, $"{order.Name}|{order.Pieces}|{order.Price:0.############}|{order.Size}|{order.Notes}|{order.Password}"));
    }

    /// <summary>How big.</summary>
    public enum Sizes
    {
        /// <summary>Small.</summary>
        Small,

        /// <summary>Large.</summary>
        Large,
    }

    private sealed class Order
    {
        public string Name { get; set; } = "";

        public int Pieces { get; set; } = 1;

        public decimal Price { get; set; } = 1.5m;

        public Sizes Size { get; set; }

        public string Notes { get; set; } = "";

        public string Password { get; set; } = "";
    }
}
