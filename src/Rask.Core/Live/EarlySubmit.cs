namespace Rask.Core.Live;

/// <summary>
///     The script in the head of a page with a handler that keeps what is pressed, typed and sent before the page's runtime is there, and says it once it is.
/// </summary>
/// <remarks>
///     <para>
///         A page is on the screen before its runtime: a form with a handler can be pressed, and nobody takes it. The browser would send it by itself,
///         and until 2027-01 it sent a GET, with everything typed, a password too, in the address, the history and the server's log. Such a form is a
///         <c>POST</c> now (<see cref="HTMLFormElement{TModel}" />), which holds with no script at all. This script keeps the submit from leaving the page.
///     </para>
///     <para>
///         The runtime calls <c>__raskEarly()</c> as it takes over: what was typed meanwhile is said to it again, for it heard none of it, and on a
///         prerendered page its first frame wrote the page's own values over it. Then the last submit kept is sent, once, when its form is still on the page and holds what it held. A plain form with no handler is the browser's, as ever.
///     </para>
///     <para>
///         A press on anything with a handler is kept too, each thing once however often it was pressed, for nothing answered: pressed again as the runtime takes
///         over, in the order it was, if it is still on the page and says what it said.
///     </para>
///     <para>
///         Written into the FIRST response only, or the published page: a live update neither builds nor sends it again, and <c>data-rask-managed</c> keeps the
///         morph off it.
///     </para>
///     <para>Inline, before the body, for a file of its own would come too late; where a page's own policy forbids inline script, the <c>POST</c> is what is left.</para>
/// </remarks>
internal static class EarlySubmit
{
    private const string HeadClose = "</head>";

    /// <summary><paramref name="html" /> with the script as the last thing in its head; as it was when it has no head, or nothing with a handler.</summary>
    internal static string AddTo(string html)
    {
        var at = html.Contains(" data-rask-on-", StringComparison.Ordinal) ? html.IndexOf(HeadClose, StringComparison.OrdinalIgnoreCase) : -1;
        return at < 0 ? html : string.Concat(html.AsSpan(0, at), Tag, html.AsSpan(at));
    }

    private const string Tag = "<script data-rask-managed>" + Js + "</script>";

    internal const string Js =
        "(function(){var w=window,T=new Map,P=new Map,h=null,C='[data-rask-on-click]',S='[data-rask-on-submit]';if(w.__raskLive)return;" +
        "function held(f){return JSON.stringify(Array.from(new FormData(f),function(e){var v=e[1];" +
        "return [e[0],typeof v==='string'?v:[v.name,v.size,v.lastModified]];}));}" +
        "function is(t){return t.options?Array.from(t.options,function(o){return o.selected;}):[t.value,t.checked];}" +
        "function typed(e){var t=e.target;if('value' in t&&t.type!=='file')T.set(t,is(t));}" +
        "function submit(e){var f=e.target;if(!f.matches||!f.matches(S))return;" +
        "e.preventDefault();e.stopImmediatePropagation();" +
        "h={f:f,b:e.submitter,v:held(f)};f.setAttribute('aria-busy','true');}" +
        "function press(e){var b=e.target.closest&&e.target.closest(C),f=b&&b.form;" +
        "if(!b||b.disabled||f&&f.matches(S)&&b.type==='submit')return;" +
        "if(!P.has(b)){P.set(b,b.textContent);b.setAttribute('aria-busy','true');}e.preventDefault();e.stopImmediatePropagation();}" +
        "function on(a){a('input',typed,true);a('change',typed,true);a('click',press,true);a('submit',submit,true);}" +
        "on(w.addEventListener.bind(w));" +
        "w.__raskEarly=function(){w.__raskLive=true;delete w.__raskEarly;on(w.removeEventListener.bind(w));" +
        "T.forEach(function(v,t){if(!t.isConnected)return;" +
        "if(String(is(t))!==String(v)){if(t.options)v.forEach(function(s,i){if(t.options[i])t.options[i].selected=s;});" +
        "else{t.value=v[0];t.checked=v[1];}}" +
        "['input','change'].forEach(function(n){t.dispatchEvent(new Event(n,{bubbles:true}));});});" +
        "P.forEach(function(s,b){b.removeAttribute('aria-busy');if(b.isConnected&&b.matches(C)&&b.textContent===s)b.click();});" +
        "if(!h)return;var f=h.f,b=h.b;f.removeAttribute('aria-busy');" +
        "if(f.isConnected&&f.matches(S)&&held(f)===h.v)f.requestSubmit(b&&b.isConnected&&b.form===f?b:undefined);h=null;};})();";
}
