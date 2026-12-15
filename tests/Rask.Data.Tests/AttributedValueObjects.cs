using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>Value objects whose columns an attribute on the property shapes instead of their own declaration.</summary>
public sealed partial class Granary : Aggregate<int>
{
    private Granary() { }

#pragma warning disable RASK128 // the attribute disagrees with RigDriver's MaxLength: 20 on purpose — it is what is tested
    [MaxLength(50)]
    public RigDriver Keeper { get; private set; }

    [StringLength(10)]
    public RigDriver Deputy { get; private set; }

    [Precision(12, 3)]
    public RigLitres Stock { get; private set; }
#pragma warning restore RASK128

    [Required]
    public RigChip? Badge { get; private set; }

    public static Task<Granary> Create(CreateRequest r) => Create<Granary>(r);
}
