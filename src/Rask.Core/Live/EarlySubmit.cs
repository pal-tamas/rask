namespace Rask.Core.Live;

/// <summary>
///     The script in the head of a page with a form that keeps a form sent before the page's runtime is there, and sends it once it is.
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
///     <para>Until then the form and the button pressed wait as they do while a live submit runs: <c>aria-busy</c>, and <c>data-loading</c> on the button, which a kit shows a spinner for.</para>
///     <para>
///         Neither is done when the words around the form have changed: the first frame of a list without keys may leave the same form standing for another
///         row, and its Delete is not the one that was pressed. Two rows whose words are exactly the same
///         can't be told apart: a list that can hold such rows gives them keys.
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

    /// <summary><paramref name="html" /> with the script as the last thing in its head; as it was when it has no head, or no form with a handler.</summary>
    internal static string AddTo(string html)
    {
        var at = html.Contains("data-rask-on-submit", StringComparison.Ordinal) ? html.IndexOf(HeadClose, StringComparison.OrdinalIgnoreCase) : -1;
        return at < 0 ? html : string.Concat(html.AsSpan(0, at), Tag, html.AsSpan(at));
    }

    private const string Tag = "<script data-rask-managed>" + Js + "</script>";

    internal const string Js =
        "(function(){var w=window,T=new Map,h=null,S='[data-rask-on-submit]';if(w.__raskLive)return;" +
        "function held(f){return JSON.stringify(Array.from(new FormData(f),function(e){var v=e[1];" +
        "return [e[0],typeof v==='string'?v:[v.name,v.size,v.lastModified]];}));}" +
        "function is(t){return t.options?Array.from(t.options,function(o){return o.selected;}):[t.value,t.checked];}" +
        "function place(n){var p=n,r=n.closest('tr,li,[role=row],[role=listitem]');" +
        "while(p&&p!==document.body&&p.textContent===n.textContent)p=p.parentElement;" +
        "return [p&&p!==document.body?p.textContent:'',r?r.textContent:''].join('\\n');}" +
        "function typed(e){var t=e.target;if('value' in t&&t.type!=='file')T.set(t,{v:is(t),p:place(t.form||t)});}" +
        "function mark(h,on){var b=h.b;function say(e,n,v){if(on)e.setAttribute(n,v);else e.removeAttribute(n);}say(h.f,'aria-busy','true');" +
        "if(on)h.m=b&&!b.hasAttribute('data-loading')&&!b.closest('[data-rask-loading=off]');" +
        "if(h.m){say(b,'data-loading','');say(b,'aria-busy','true');}}" +
        "function submit(e){var f=e.target;if(!f.matches||!f.matches(S))return;" +
        "e.preventDefault();e.stopImmediatePropagation();if(h)mark(h,false);" +
        "h={f:f,b:e.submitter,v:held(f),p:place(f)};mark(h,true);}" +
        "function on(a){a('input',typed,true);a('change',typed,true);a('submit',submit,true);}" +
        "on(w.addEventListener.bind(w));" +
        "w.__raskEarly=function(){w.__raskLive=true;delete w.__raskEarly;on(w.removeEventListener.bind(w));" +
        "var ok=h&&h.f.isConnected&&place(h.f)===h.p;" +
        "T.forEach(function(k,t){if(!t.isConnected||place(t.form||t)!==k.p)return;var v=k.v;" +
        "if(String(is(t))!==String(v)){if(t.options)v.forEach(function(s,i){if(t.options[i])t.options[i].selected=s;});" +
        "else{t.value=v[0];t.checked=v[1];}}" +
        "['input','change'].forEach(function(n){t.dispatchEvent(new Event(n,{bubbles:true}));});});" +
        "if(!h)return;var f=h.f,b=h.b;mark(h,false);" +
        "if(ok&&f.isConnected&&f.matches(S)&&held(f)===h.v)f.requestSubmit(b&&b.isConnected&&b.form===f?b:undefined);h=null;};})();";
}
