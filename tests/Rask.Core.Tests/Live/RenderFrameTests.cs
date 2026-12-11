using System.Text;
using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

using static Rask.Core.Tests.Markup;

// Phase 1 PR #1: verify FrameWriter emits the expected sequence when HtmlSerializer
// runs under a FrameSinkScope. The frame stream is the data the diff codec will
// consume, so the contract here pins down what every later phase relies on.
public partial class RenderFrameTests
{
    [Fact]
    public void Serializing_emits_element_open_and_close_frames_with_the_subtree_length()
    {
        // <div class="x"><span>hi</span></div>
        // Expected frames: Element(div) [SubtreeLength=4]
        //                    Attribute(class, x)
        //                    Element(span) [SubtreeLength=2]
        //                      Text(hi)
        var tree = Div.Class("x")[Span["hi"]];

        var frames = RenderAndCaptureFrames(tree);

        Assert.Equal(4, frames.Length);
        Assert.Equal(RenderFrameKind.Element, frames[0].Kind);
        Assert.Equal("div", frames[0].Name);
        Assert.Equal(4, frames[0].SubtreeLength);
        Assert.Equal(RenderFrameKind.Attribute, frames[1].Kind);
        Assert.Equal("class", frames[1].Name);
        Assert.Equal("x", frames[1].Value);
        Assert.Equal(RenderFrameKind.Element, frames[2].Kind);
        Assert.Equal("span", frames[2].Name);
        Assert.Equal(2, frames[2].SubtreeLength);
        Assert.Equal(RenderFrameKind.Text, frames[3].Kind);
        Assert.Equal("hi", frames[3].Name);
    }

    [Fact]
    public void Serializing_without_a_frame_scope_leaves_the_html_output_unchanged()
    {
        // Sanity: the frame-producing path must be invisible when no scope is active.
        // If a future change inadvertently activates the scope unconditionally, this
        // test catches the leak.
        var tree = Div.Class("x").Id("y")[Span["hi"]];

        var sb = new StringBuilder();
        HtmlSerializer.Serialize(tree, sb);

        // Per docs/development-workflow.md#the-load-bearing-invariants: id, class, style, …, data-*, …, tag-specific.
        Assert.Equal("<div id=\"y\" class=\"x\"><span>hi</span></div>", sb.ToString());
        Assert.Null(FrameSinkScope.Current);
    }

    [Fact]
    public void Serializing_a_doctype_and_a_fragment_emits_a_doctype_frame_and_walks_the_fragment_children()
    {
        Component tree = [Doctype, Div["hi"]];

        var frames = RenderAndCaptureFrames(tree);

        Assert.Equal(3, frames.Length);
        Assert.Equal(RenderFrameKind.Doctype, frames[0].Kind);
        Assert.Equal(RenderFrameKind.Element, frames[1].Kind);
        Assert.Equal("div", frames[1].Name);
        Assert.Equal(2, frames[1].SubtreeLength);
        Assert.Equal(RenderFrameKind.Text, frames[2].Kind);
    }

    [Fact]
    public void A_serialized_self_closing_element_has_subtree_length_one_and_the_self_closing_flag_set()
    {
        var tree = Br;

        var frames = RenderAndCaptureFrames(tree);

        Assert.Single(frames);
        Assert.Equal(RenderFrameKind.Element, frames[0].Kind);
        Assert.Equal("br", frames[0].Name);
        Assert.Equal(1, frames[0].SubtreeLength);
        Assert.True(frames[0].SelfClosing);
    }

    [Fact]
    public void Serializing_nested_attributes_preserves_their_order()
    {
        // Element + multiple attributes: SubtreeLength must include all of them so a
        // diff consumer can skip the whole element by jumping (i + SubtreeLength).
        var tree = A.Href("https://example.com").Target("_blank").Rel("noopener").Class("lnk").Id("go")["open"];

        var frames = RenderAndCaptureFrames(tree);

        var anchor = frames[0];
        Assert.Equal(RenderFrameKind.Element, anchor.Kind);
        Assert.Equal("a", anchor.Name);
        // 1 element + N attributes + 1 text = anchor.SubtreeLength
        var attrCount = 0;
        for (var i = 1; i < frames.Length - 1; i++)
        {
            if (frames[i].Kind == RenderFrameKind.Attribute)
            {
                attrCount++;
            }
        }

        Assert.Equal(frames.Length, anchor.SubtreeLength);
        Assert.True(attrCount >= 3, $"expected at least 3 attributes (id/class + href), got {attrCount}");
        Assert.Equal(RenderFrameKind.Text, frames[^1].Kind);
        Assert.Equal("open", frames[^1].Name);
    }

    private static RenderFrame[] RenderAndCaptureFrames(Component tree)
    {
        var sb = new StringBuilder();
        var frames = new FrameWriter();
        using (FrameSinkScope.Push(frames))
        {
            HtmlSerializer.Serialize(tree, sb);
        }

        return frames.WrittenSpan.ToArray();
    }
}
