namespace Rask.Site.DataDemo;

/// <summary>Where an order is: placed, then shipped — after which nothing about it changes.</summary>
public enum OrderStatus
{
    /// <summary>Taken, and still open to change.</summary>
    Placed,

    /// <summary>Gone out: closed to every change.</summary>
    Shipped,
}
