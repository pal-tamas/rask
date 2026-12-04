using Rask.Cqrs;
using Rask.Query;

namespace Rask.Site.Features;

public sealed record GetParcel(int Id) : IQuery<Parcel?>;
