using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

public sealed partial record BeaconName(string Value) : Text(Value, MaxLength: 20), Unique;

/// <summary>A beacon only a keeper writes, its name one of its kind.</summary>
[Authorize(Roles = "Keeper")]
public sealed partial class Beacon : Aggregate<Guid>
{
    public const string Dark = "A dark beacon is not dimmed.";

    private Beacon() { }

    public BeaconName Name { get; private set; }

    public int Light { get; private set; }

    public static Task<Beacon> Create(CreateRequest r) => Create<Beacon>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public new void Delete() => base.Delete();

    public void Dim() => Conflict.When(Light == 0, Dark);
}

public sealed partial record CutterName(string Value) : Text(Value, MaxLength: 20), Unique;

/// <summary>A cutter only its own master writes: a policy asked of the cutter itself.</summary>
[Authorize(Policy = nameof(MastersCutter))]
public sealed partial class Cutter : Aggregate<Guid>
{
    public const string Aground = "She is aground.";

    private Cutter() { }

    public CutterName Name { get; private set; }

    public string Master { get; private set; } = "";

    public bool IsAground { get; private set; }

    public static Task<Cutter> Create(CreateRequest r) => Create<Cutter>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public new void Delete() => base.Delete();

    public void Strand() => IsAground = true;

    public void Sail() => Conflict.When(IsAground, Aground);
}

public sealed record MastersCutter : IAuthorizationRequirement;

/// <summary>Met when the signed-in user's name is the cutter's master.</summary>
public sealed class MastersCutterHandler : AuthorizationHandler<MastersCutter, Cutter>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MastersCutter requirement, Cutter resource)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(resource);
        if (string.Equals(context.User.Identity?.Name, resource.Master, StringComparison.Ordinal))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
