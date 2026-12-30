namespace Rask;

/// <summary>shadcn's <c>PaginationLink</c>: a page of the list, by its address, or by what a press runs where the page turns its rows where it stands. With neither there is no page that way.</summary>
public abstract partial class UiPaginationLinkBase : UiButtonBase
{
    private protected override bool Off => base.Off || (Goal is null && !OnClick.HasValue);
}
