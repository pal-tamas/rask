using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;

namespace Rask.Core.Tests.Forms;

// A field is named by its [Display] name, the one attribute Rask names a field by; a [DisplayName] names nothing, so a
// field carrying only that keeps no name of its own.
public class DisplayMessageTests
{
    [Fact]
    public void The_bound_member_of_an_expression_is_named_by_its_attributes()
    {
        var person = new Person();

        var names = (DisplayNames.Of(() => person.Given), DisplayNames.Of(() => person.Family), DisplayNames.Of(() => person.Plain));

        Assert.Equal(("Given name", (string?)null, (string?)null), names);
    }

    private sealed class Person
    {
        [Display(Name = "Given name")] public string? Given { get; set; }

#pragma warning disable RASK131 // The [DisplayName] Rask does not read is what this field is here to prove.
        [DisplayName("Surname")] public string? Family { get; set; }
#pragma warning restore RASK131

        public string? Plain { get; set; }
    }
}
