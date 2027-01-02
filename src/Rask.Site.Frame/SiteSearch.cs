using Rask.Core.Live;

namespace Rask.Site.Frame;

/// <summary>
///     The search of the documentation: a window that opens from the bar (or with ⌘K, Ctrl+K and /), takes words, and lists the pages whose name or group has them
///     all. It reads <see cref="SiteAddress.SearchIndex" /> once, when first opened, and is the browser's alone: a page needs no app started for it.
/// </summary>
public sealed partial class SiteSearch : Component
{
    // Once per page: the app's first frame wipes the prerendered element and its script is met again.
    private const string Does = """
        (function(){
        if(window.raskSearchKey)return;window.raskSearchKey=true;
        var index=null,shown=[],at=0,box,input,list,wanted=false;
        function dlg(){return document.getElementById('site-search');}
        function load(){
          if(index)return;index=[];
          fetch(dlg().dataset.index).then(function(r){return r.json();}).then(function(x){index=x;draw();}).catch(function(){index=null;});
        }
        function draw(){
          var words=input.value.toLocaleLowerCase().split(/\s+/).filter(Boolean),found=[];
          (index||[]).forEach(function(e){
            var says=(e.n+' '+e.g).toLocaleLowerCase();
            if(words.every(function(w){return says.indexOf(w)>=0;}))found.push({e:e,rank:e.n.toLocaleLowerCase().indexOf(words[0]||'')===0?0:1});
          });
          found.sort(function(a,b){return a.rank-b.rank;});
          shown=found.slice(0,40).map(function(f){return f.e;});
          list.textContent='';
          var group=null;
          shown.forEach(function(e,i){
            if(e.g!==group){group=e.g;var h=document.createElement('p');h.className='px-3 pt-3 pb-1 text-xs text-muted-foreground';h.textContent=group;list.appendChild(h);}
            var a=document.createElement('a');a.href=e.a;a.textContent=e.n;a.dataset.i=i;
            a.className='flex items-center rounded-md px-3 py-2 text-sm text-foreground no-underline';list.appendChild(a);
          });
          if(!shown.length){var p=document.createElement('p');p.className='px-3 py-6 text-center text-sm text-muted-foreground';p.textContent=index&&index.length?'No results.':'';list.appendChild(p);}
          at=0;mark();
        }
        function mark(){
          list.querySelectorAll('a').forEach(function(a){
            var on=+a.dataset.i===at;a.classList.toggle('bg-muted',on);if(on)a.scrollIntoView({block:'nearest'});
          });
        }
        // The menu is open or shut as the page says, on the page's own element: a press that comes before the menu is parsed is not lost, for the menu is shown when it arrives.
        function shut(on){
          document.documentElement.toggleAttribute('data-menu-open',on);document.body.classList.toggle('overflow-hidden',on);
          var b=document.querySelector('[data-menu-toggle]');if(b)b.setAttribute('aria-expanded',on);
        }
        // The button says what the page says: the app's first frame draws it as it was rendered, and the menu may have been opened since.
        function sync(){var b=document.querySelector('[data-menu-toggle]'),on=String(document.documentElement.hasAttribute('data-menu-open'));if(b&&b.getAttribute('aria-expanded')!==on)b.setAttribute('aria-expanded',on);}
        function open(){
          var d=dlg();if(!d){wanted=true;return;}if(d.open)return;
          box=d;input=d.querySelector('input');list=d.querySelector('[data-results]');
          d.showModal();load();input.value='';draw();input.focus();
        }
        document.addEventListener('click',function(e){
          var t=e.target.closest&&e.target.closest('[data-search]');
          if(t){e.preventDefault();open();return;}
          var m=e.target.closest&&e.target.closest('[data-menu-toggle]');
          if(m){shut(!document.documentElement.hasAttribute('data-menu-open'));return;}
          if(e.target.closest&&e.target.closest('#site-menu a'))shut(false);
          if(e.target===box)box.close();
        });
        document.addEventListener('keydown',function(e){
          var t=e.target;
          if(e.key==='Escape'&&document.documentElement.hasAttribute('data-menu-open')){shut(false);var b=document.querySelector('[data-menu-toggle]');if(b)b.focus();}
          if(box&&box.open){
            if(e.key==='Escape'){e.preventDefault();box.close();return;}
            if(e.key==='ArrowDown'){e.preventDefault();at=Math.min(at+1,shown.length-1);mark();}
            else if(e.key==='ArrowUp'){e.preventDefault();at=Math.max(at-1,0);mark();}
            else if(e.key==='Enter'&&shown[at]){e.preventDefault();location.href=shown[at].a;}
            return;
          }
          var typing=t&&(t.isContentEditable||/^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName));
          if((e.key==='k'&&(e.metaKey||e.ctrlKey))||(e.key==='/'&&!typing&&!e.metaKey&&!e.ctrlKey&&!e.altKey)){e.preventDefault();open();}
        });
        var revealed=null,queued=false;
        // Where the menu stands is the reader's, until the page changes: then the current entry is brought into view, the first time and after each navigation.
        function reveal(){
          queued=false;
          var nav=document.getElementById('site-menu'),cur=nav&&nav.querySelector('[aria-current=page]');
          if(!cur||cur.getAttribute('href')===revealed)return;
          revealed=cur.getAttribute('href');
          if(nav.scrollHeight>nav.clientHeight)nav.scrollTop=Math.max(0,cur.offsetTop-nav.clientHeight/2);
        }
        // A press before the window is parsed opens it as soon as the page has it.
        new MutationObserver(function(){if(wanted&&dlg()){wanted=false;open();}sync();if(!queued){queued=true;requestAnimationFrame(reveal);}}).observe(document.documentElement,{subtree:true,childList:true,attributes:true,attributeFilter:['aria-current','aria-expanded']});
        document.addEventListener('DOMContentLoaded',reveal);if(document.readyState!=='loading')reveal();
        document.addEventListener('close',function(e){
          if(e.target!==box)return;
          var b=[].find.call(document.querySelectorAll('[data-search]'),function(x){return x.offsetParent!==null;});
          if(b)b.focus();
        },true);
        document.addEventListener('input',function(e){if(e.target.closest&&e.target.closest('#site-search'))draw();});
        })();
        """;

    /// <inheritdoc />
    protected override Component? HeadAssets => Script[Raw.Value(Does)];

    /// <inheritdoc />
    protected override Component? Render() =>
        Dialog.Id("site-search").Data("index", LiveOptions.PathBase + SiteAddress.SearchIndex).Aria("label", "Search documentation")
            .Class("fixed top-[12vh] left-1/2 m-0 w-[calc(100%-2rem)] max-w-xl -translate-x-1/2 overflow-hidden rounded-xl border bg-popover p-0 text-popover-foreground shadow-2xl backdrop:bg-black/50")[
                Div.Class("flex items-center gap-2 border-b px-3 py-3")[
                    Lucide.Search.Class("size-4 shrink-0 text-muted-foreground"),
                    Input.Of<string>().Type(InputType.Search).Aria("label", "Search documentation").Placeholder("Search documentation...")
                        .Class("min-w-0 flex-1 bg-transparent text-sm outline-none placeholder:text-muted-foreground [&::-webkit-search-cancel-button]:hidden"),
                    Ui.Kbd["esc"]],
                // Opaque: the script alone draws in it, and the app's first frame would empty it under a reader who searches already.
                Div.Data(("results", ""), ("rask-opaque", "")).Class("max-h-[60vh] overflow-auto px-2 pb-2")];
}
