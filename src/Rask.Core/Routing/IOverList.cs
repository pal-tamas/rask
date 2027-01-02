namespace Rask.Core.Routing;

// What the router reads off an Over<TList> without knowing TList.
internal interface IOverList
{
    Type List { get; }
}
