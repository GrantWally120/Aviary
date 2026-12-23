namespace Aviary;

/// <summary>
/// Aviary's own pages. Real browsers render their settings as a web page too — chrome://,
/// edge:// and brave:// are all HTML — so this is the authentic shape rather than a
/// shortcut, and it means Settings can be redesigned without touching any XAML.
///
/// Both pages talk back to C# through window.chrome.webview.postMessage. The host trusts
/// a message only because these documents are navigated to by NavigateToString and never
/// from the network.
/// </summary>
internal static class InternalPages
{
    private const string SharedCss = """
  :root{
    color-scheme: light dark;
    --bg:#FFFFFF; --panel:#FFFFFF; --panel-2:#F6F6F7;
    --ink:rgba(0,0,0,.85); --ink-2:rgba(0,0,0,.50); --ink-3:rgba(0,0,0,.32);
    --line:rgba(0,0,0,.10); --line-soft:rgba(0,0,0,.06);
    --fill:rgba(0,0,0,.045); --fill-hover:rgba(0,0,0,.06);
    --accent:#007AFF; --sel:rgba(0,122,255,.12);
  }
  @media (prefers-color-scheme: dark){
    :root{
      --bg:#1E1E1E; --panel:#2C2C2E; --panel-2:#252527;
      --ink:rgba(255,255,255,.92); --ink-2:rgba(255,255,255,.55); --ink-3:rgba(255,255,255,.34);
      --line:rgba(255,255,255,.12); --line-soft:rgba(255,255,255,.07);
      --fill:rgba(255,255,255,.06); --fill-hover:rgba(255,255,255,.10);
      --accent:#0A84FF; --sel:rgba(10,132,255,.20);
    }
  }
  *{box-sizing:border-box;}
  html,body{height:100%;margin:0;}
  body{
    background:var(--bg); color:var(--ink);
    font:400 14px/1.6 "Segoe UI Variable Text","Segoe UI",system-ui,sans-serif;
    letter-spacing:-.006em;
    -webkit-user-select:none; user-select:none;
  }
  ::selection{background:var(--sel);}
  ::-webkit-scrollbar{width:10px;height:10px;}
  ::-webkit-scrollbar-thumb{background:rgba(128,128,128,.32);border-radius:99px;border:3px solid transparent;background-clip:content-box;}
  ::-webkit-scrollbar-track{background:transparent;}
""";

    // ══ SETTINGS ═══════════════════════════════════════════════════════════
    // Data-driven on purpose. Adding Phase 5's Experimental menu means appending one
    // object to SECTIONS — no new markup, no new CSS.

    public const string Settings = """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<!--__AVIARY_CSP__-->
<title>Settings</title>
<style>
""" + SharedCss + """
  body{display:grid;grid-template-columns:248px minmax(0,1fr);}
  nav{
    border-right:1px solid var(--line-soft);overflow-y:auto;padding:22px 12px 40px;
    background:var(--panel-2);
  }
  .brand{display:flex;align-items:center;gap:10px;padding:0 10px 18px;}
  .brand svg{width:20px;height:20px;}
  .brand b{font-size:15px;font-weight:600;letter-spacing:-.014em;}
  nav button{
    display:flex;align-items:center;gap:11px;width:100%;
    border:0;background:transparent;color:var(--ink);cursor:default;
    font:500 13.5px/1 inherit;letter-spacing:-.004em;
    padding:0 10px;height:34px;border-radius:7px;text-align:left;
    transition:background-color 120ms cubic-bezier(.25,.1,.25,1);
  }
  nav button:hover{background:var(--fill);}
  nav button[aria-current="true"]{background:var(--sel);color:var(--accent);}
  nav button svg{width:16px;height:16px;flex:0 0 auto;opacity:.85;}
  nav hr{border:0;border-top:1px solid var(--line-soft);margin:10px 10px;}

  main{overflow-y:auto;padding:34px 0 80px;}
  .pane{width:min(680px,100% - 88px);margin-inline:auto;display:none;}
  .pane.on{display:block;}
  h1{font-size:26px;font-weight:600;letter-spacing:-.022em;margin:0 0 6px;}
  .lede{color:var(--ink-2);margin:0 0 26px;font-size:14px;}
  .group{
    background:var(--panel);border:1px solid var(--line-soft);border-radius:12px;
    margin-bottom:18px;
    /* NOT overflow:hidden — a dropdown opening near the bottom row has to be able to
       escape the card, or its last options get clipped off. */
  }
  .row{
    display:flex;align-items:center;gap:18px;padding:14px 18px;min-height:60px;
    position:relative;
  }
  /* The open row floats above its neighbours so the popup is never covered. */
  .row:has(.sel__btn[aria-expanded="true"]){z-index:30;}
  .row + .row{border-top:1px solid var(--line-soft);}
  .row__t{flex:1;min-width:0;}
  .row__t b{display:block;font-weight:500;font-size:14px;}
  .row__t span{display:block;color:var(--ink-2);font-size:12.5px;line-height:1.5;margin-top:3px;}
  /* Beta Prep 2: a word or a date set inside a sentence, not on a line of its own. */
  .row__t span .inl{display:inline;margin-top:0;}
  /* OUR OWN DROPDOWN, not a native <select>.
     A native select's popup is drawn by Windows, not by the page: in dark mode Chromium
     paints that list white while the text stays light, so you get a white box with only
     the hovered row legible. No CSS reaches inside it — and even if it did, an OS list
     would never look like Safari. So the popup is ours. */
  .sel{position:relative;flex:0 0 auto;}
  .sel__btn{
    display:flex;align-items:center;gap:10px;
    border:1px solid var(--line);background:var(--fill);color:var(--ink);
    font:500 13px/1 inherit;padding:9px 11px;border-radius:7px;cursor:default;
    min-width:150px;text-align:left;
    transition:background-color 120ms cubic-bezier(.25,.1,.25,1),border-color 120ms cubic-bezier(.25,.1,.25,1);
  }
  .sel__btn:hover{background:var(--fill-hover);}
  .sel__btn[aria-expanded="true"]{border-color:var(--accent);}
  .sel__btn span{flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;}
  .sel__btn svg{width:10px;height:7px;flex:0 0 auto;opacity:.55;
    transition:transform 160ms cubic-bezier(.32,.72,0,1);}
  .sel__btn[aria-expanded="true"] svg{transform:rotate(180deg);}
  .sel__pop{
    position:absolute;top:calc(100% + 6px);right:0;z-index:40;min-width:100%;
    background:var(--panel);border:1px solid var(--line);border-radius:10px;padding:5px;
    box-shadow:0 1px 2px rgba(0,0,0,.16),0 10px 30px rgba(0,0,0,.28);
    display:grid;gap:1px;
    transform-origin:top right;
    animation:pop 150ms cubic-bezier(.32,.72,0,1);
  }
  /* MUST come after the rule above.
     The browser hides [hidden] elements with display:none from its own stylesheet, which
     any author rule setting display outranks. Without this line every popup is open from
     the moment the page loads and no click can ever close one — which is exactly what
     happened. */
  .sel__pop[hidden]{display:none;}
  @keyframes pop{from{opacity:0;transform:scale(.96) translateY(-4px);}to{opacity:1;transform:none;}}
  .sel__opt{
    display:flex;align-items:center;gap:9px;width:100%;
    border:0;background:transparent;color:var(--ink);cursor:default;
    font:450 13px/1 inherit;padding:0 10px;height:32px;border-radius:6px;text-align:left;
    white-space:nowrap;
  }
  .sel__opt:hover{background:var(--fill-hover);}
  .sel__opt[aria-selected="true"]{color:var(--accent);font-weight:600;}
  .sel__opt i{width:12px;flex:0 0 auto;font-style:normal;opacity:0;}
  .sel__opt[aria-selected="true"] i{opacity:1;}
  .sel[data-disabled="true"]{opacity:.4;pointer-events:none;}

  /* M4.9 — Safety Check. The mark says the kind of line before the words do. */
  .sc-head{display:flex;align-items:center;justify-content:space-between;gap:12px;margin:4px 0 12px;}
  .sc-head b{font-size:15px;font-weight:600;}
  .sc-row{align-items:flex-start;}
  .sc-dot{flex:0 0 22px;height:22px;border-radius:50%;display:grid;place-items:center;font:700 12px/1 inherit;color:#fff;margin-top:1px;}
  .sc-ok{background:#2eb867;} .sc-warn{background:#f08c1a;} .sc-info{background:var(--accent);} .sc-tip{background:#8e8cf0;}
  /* Beta Prep 2 — the score card: how many of the plain protections are on, as a ring. */
  .sc-card{display:flex;align-items:center;gap:18px;padding:18px;}
  .sc-ring{--p:0;position:relative;flex:0 0 66px;height:66px;border-radius:50%;display:grid;place-items:center;
    background:conic-gradient(#2eb867 calc(var(--p) * 1%), var(--fill) 0);transition:--p 400ms;}
  .sc-ring[data-level="warn"]{background:conic-gradient(#f08c1a calc(var(--p) * 1%), var(--fill) 0);}
  .sc-ring::before{content:"";position:absolute;inset:7px;border-radius:50%;background:var(--panel);}
  .sc-ring b{position:relative;font-size:15px;font-weight:600;font-variant-numeric:tabular-nums;}
  .sc-card__t{flex:1;min-width:0;}
  .sc-card__t b{display:block;font-size:15px;font-weight:600;}
  .sc-card__t span{display:block;color:var(--ink-2);font-size:12.5px;line-height:1.5;margin-top:3px;}
  .row__t b .sc-area{display:inline-block;margin-left:8px;padding:2px 7px;border-radius:99px;background:var(--fill);
    color:var(--ink-2);font:500 11px/1.3 inherit;font-style:normal;vertical-align:1px;}
  /* Beta Prep 2 — Appearance → Look: the two looks as small drawn pictures. `.row__t` in the
     selectors for the same specificity reason as the icon tiles below. */
  .row__t .looktiles{display:flex;gap:12px;margin-top:12px;}
  .looktile{position:relative;flex:0 0 150px;height:94px;padding:0;border:1px solid var(--line);border-radius:10px;
    background:var(--fill);overflow:hidden;cursor:default;font:inherit;color:var(--ink-2);
    transition:border-color 140ms,box-shadow 140ms,color 140ms;}
  .looktile:hover{color:var(--ink);}
  .looktile[aria-pressed="true"]{border-color:var(--accent);color:var(--ink);
    box-shadow:0 0 0 2px color-mix(in srgb,var(--accent) 34%,transparent);}
  .looktile i{position:absolute;display:block;}
  .looktile em{position:absolute;left:10px;bottom:6px;font-style:normal;font-size:11.5px;font-weight:600;}
  .looktile--classic .lt__bar{left:0;right:0;top:0;height:20px;background:var(--panel);border-bottom:1px solid var(--line);}
  .looktile--classic .lt__tabs{left:0;right:0;top:21px;height:11px;background:var(--panel-2);border-bottom:1px solid var(--line-soft);}
  .looktile--classic .lt__page{left:0;right:0;top:33px;bottom:24px;background:var(--panel);opacity:.55;}
  .looktile--prism{background:linear-gradient(135deg,color-mix(in srgb,var(--accent) 30%,var(--fill)),var(--fill) 62%);}
  .looktile--prism .lt__bar{left:8px;right:8px;top:7px;height:16px;border-radius:9px;
    background:color-mix(in srgb,var(--panel) 60%,transparent);border:1px solid color-mix(in srgb,#fff 30%,transparent);
    box-shadow:0 2px 6px rgba(0,0,0,.16);}
  .looktile--prism .lt__tabs{left:8px;right:8px;top:27px;height:10px;border-radius:6px;
    background:color-mix(in srgb,var(--panel) 44%,transparent);border:1px solid color-mix(in srgb,#fff 22%,transparent);}
  .looktile--prism .lt__page{left:8px;right:8px;top:41px;bottom:24px;border-radius:7px;background:color-mix(in srgb,var(--panel) 78%,transparent);}
  /* M4.9 — Forgetful sites, one line each. `.row__t` for the same specificity reason as the tiles. */
  .row__t .fg{display:flex;flex-direction:column;gap:6px;margin-top:10px;}
  .row__t .fg__row{display:flex;align-items:center;gap:10px;margin:0;}
  .row__t .fg__row b{color:var(--ink);font-weight:600;}
  .row__t .fg__row em{font-style:normal;flex:1;}
  .row__t .fg i{font-style:normal;color:var(--ink-3);}

  /* M4.8 (bug 77) — the App Icon row shows both tiles, so picking one is visibly something.
     The taskbar and Alt-Tab are the only other places it shows, and neither is on this page.
     Selectors carry `.row__t` for the same reason as the rule above: `.row__t span` sets
     display:block and would otherwise win on specificity and stack these. */
  .row__t .icotiles{display:flex;gap:14px;margin-top:10px;}
  .row__t .icotile{display:flex;flex-direction:column;align-items:center;gap:5px;width:auto;}
  .row__t .icotile svg{
    width:44px;height:44px;border-radius:13px;
    box-shadow:0 1px 3px rgba(0,0,0,.28);
    outline:2px solid transparent;outline-offset:3px;
    transition:outline-color var(--m-std) var(--m-ease);
  }
  .row__t .icotile i{display:block;font-style:normal;font-size:11px;color:var(--ink-3);margin:0;}
  .row__t .icotile[data-on="true"] svg{outline-color:var(--accent);}
  .row__t .icotile[data-on="true"] i{color:var(--accent);font-weight:600;}
  .sw{
    width:40px;height:24px;border-radius:99px;background:var(--fill-hover);position:relative;
    flex:0 0 auto;cursor:default;border:0;padding:0;
    transition:background-color 180ms cubic-bezier(.32,.72,0,1);
  }
  .sw::after{
    content:"";position:absolute;top:3px;left:3px;width:18px;height:18px;border-radius:50%;
    background:#fff;box-shadow:0 1px 2px rgba(0,0,0,.28);
    transition:transform 180ms cubic-bezier(.32,.72,0,1);
  }
  .sw[aria-checked="true"]{background:var(--accent);}
  .sw[aria-checked="true"]::after{transform:translateX(16px);}
  .sw[disabled]{opacity:.4;}
  .btn{
    border:1px solid var(--line);background:var(--fill);color:var(--ink);
    font:500 13px/1 inherit;padding:9px 14px;border-radius:7px;cursor:default;
  }
  .btn:hover{background:var(--fill-hover);}
  .btn--danger{color:#FF453A;border-color:rgba(255,69,58,.34);}
  .btns{display:flex;gap:8px;flex:0 0 auto;}
  /* A row's expandable detail — "What Aviary collects". */
  .more{margin-top:8px;}
  .more summary{
    display:inline-flex;align-items:center;gap:7px;cursor:default;list-style:none;
    color:var(--accent);font-size:12.5px;font-weight:500;
  }
  .more summary::-webkit-details-marker{display:none;}
  .more summary::before{
    content:"";width:5px;height:5px;margin-top:-2px;
    border-right:1.5px solid currentColor;border-bottom:1.5px solid currentColor;
    transform:rotate(-45deg);transition:transform 160ms cubic-bezier(.32,.72,0,1);
  }
  .more[open] summary::before{transform:rotate(45deg);margin-top:-4px;}
  .more__body{margin-top:10px;font-size:12.5px;line-height:1.55;color:var(--ink-2);
    -webkit-user-select:text;user-select:text;}
  .more__body ol{margin:0 0 6px;padding-left:22px;display:grid;gap:6px;}
  .more__body ul{margin:4px 0 8px;padding-left:18px;display:grid;gap:3px;}
  /* `.row__t b` makes a row's TITLE a block; bold words inside a description or the list
     must stay in their sentence. */
  .row__t span b,.more__body b{display:inline;color:var(--ink);font-weight:600;font-size:inherit;}
  .more__body p{margin:8px 0 0;}
  .more__h{font-weight:600;color:var(--ink);margin-top:12px !important;}
  /* "Restart Aviary to apply" under an engine switch whose saved value is not yet the one
     the running engine started with. */
  .note{display:block;margin-top:6px;font-size:12px;font-weight:600;color:#FF9500 !important;}
  .btn.btn--note{margin-left:8px;padding:3px 9px;font-size:11.5px;vertical-align:baseline;}
  /* M6: Experimental's badges and its "What might happen" line. */
  .row__t b.xt{display:flex;align-items:center;flex-wrap:wrap;gap:4px 8px;}
  /* `.row__t` on each, for the same reason as above: `.row__t span` would otherwise win. */
  .row__t .xb{display:inline-block;font:600 10.5px/1 inherit;letter-spacing:.01em;padding:3px 7px;border-radius:99px;
    white-space:nowrap;margin:0;line-height:1;}
  .row__t .xb--safe{color:#1d7a43;background:rgba(46,184,103,.16);}
  .row__t .xb--looks{color:#8a5a00;background:rgba(240,168,26,.20);}
  .row__t .xb--privacy{color:#0a5ec2;background:rgba(10,132,255,.15);}
  @media (prefers-color-scheme: dark){
    .row__t .xb--safe{color:#63d98f;background:rgba(46,184,103,.20);}
    .row__t .xb--looks{color:#ffc75a;background:rgba(240,168,26,.20);}
    .row__t .xb--privacy{color:#6fb3ff;background:rgba(10,132,255,.22);}
  }
  .row__t .xlegend .xb{margin:0 4px 0 0;vertical-align:1px;}
  .row__t .might{margin-top:4px;}
  /* Website data: one line per site, its sizes, and Remove. */
  .sitedata{margin-top:12px;display:grid;gap:2px;max-height:340px;overflow-y:auto;}
  .sitedata[hidden]{display:none;}
  .sd{display:flex;align-items:center;gap:12px;padding:7px 10px;border-radius:7px;background:var(--fill);}
  .sd b{flex:1;min-width:0;font-weight:500;font-size:13px;color:var(--ink);overflow:hidden;text-overflow:ellipsis;white-space:nowrap;display:block;}
  .sd i{font-style:normal;font-size:12px;color:var(--ink-2);white-space:nowrap;}
  .sd button{border:1px solid var(--line);background:var(--panel);color:var(--ink);font:500 12px/1 inherit;
    padding:6px 10px;border-radius:6px;cursor:default;}
  .sd button:hover{background:var(--fill-hover);}
  .sd button[disabled]{opacity:.45;}
  .sd__empty{font-size:12.5px;color:var(--ink-2);padding:4px 0;}

  /* The keyboard shortcuts list (M4.5). */
  .keys{display:grid;gap:14px;}
  .keys h4{margin:0 0 6px;font:600 12px/1 inherit;color:var(--ink-2);}
  .keys dl{margin:0;display:grid;grid-template-columns:auto 1fr;gap:5px 14px;align-items:baseline;}
  .keys dt{margin:0;white-space:nowrap;}
  .keys dd{margin:0;font-size:12.5px;color:var(--ink);}
  .keys kbd{display:inline-block;padding:2px 6px;border:1px solid var(--line);border-bottom-width:2px;
    border-radius:5px;background:var(--panel-2);color:var(--ink);font:500 11px/1.4 ui-monospace,"Cascadia Mono",Consolas,monospace;}

  /* "Show keyboard focus clearly" (M4.5). :focus-visible only, so a mouse click never draws
     it; !important because several controls here paint their own focus. */
  html[data-focus="clear"] :focus-visible{outline:3px solid var(--accent)!important;outline-offset:2px!important;}
  html[data-focus="clear"] .sw:focus-visible,html[data-focus="clear"] .btn:focus-visible{border-radius:8px;}
  /* A list's credit sits under its counts, not run on after them (M4.5). */
  .more__body li small{display:block;margin-top:2px;}

  /* Shields, M4.5: what it stopped, each site's own setting, and your own rules. */
  .shx{display:grid;gap:16px;}
  .shx__n{display:flex;gap:22px;flex-wrap:wrap;}
  .shx__n > div{min-width:120px;}
  .shx__n b{display:block;font:600 21px/1.15 inherit;color:var(--ink);font-variant-numeric:tabular-nums;}
  .shx__n span{display:block;font-size:11.5px;color:var(--ink-2);}
  .shx__n span + span{color:var(--ink-3);}
  .shx__days{display:grid;grid-template-columns:repeat(7,1fr);gap:6px;align-items:end;height:56px;}
  .shx__days i{display:block;border-radius:3px 3px 1px 1px;background:var(--accent);opacity:.85;min-height:2px;
    transition:height .38s cubic-bezier(.32,.72,0,1);}
  [data-motion="off"] .shx__days i{transition:none;}
  .shx__lab{display:grid;grid-template-columns:repeat(7,1fr);gap:6px;font-size:10.5px;color:var(--ink-3);text-align:center;}
  .shx__two{display:grid;grid-template-columns:1fr 1fr;gap:20px;}
  .shx h4{margin:0 0 7px;font:600 12px/1 inherit;color:var(--ink-2);}
  .shx ol{margin:0;padding:0;list-style:none;display:grid;gap:4px;}
  .shx ol li{display:flex;gap:10px;align-items:baseline;font-size:12px;color:var(--ink);}
  .shx ol li span{flex:1;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;}
  .shx ol li i{font-style:normal;color:var(--ink-2);font-variant-numeric:tabular-nums;}
  .shx__none{font-size:12.5px;color:var(--ink-2);}
  @media (max-width:760px){ .shx__two{grid-template-columns:1fr;} }

  .segsm{display:flex;gap:2px;background:var(--fill);border-radius:8px;padding:2px;flex:0 0 auto;}
  .segsm button{border:0;background:transparent;color:var(--ink-2);font:500 11.5px/1 inherit;
    padding:6px 9px;border-radius:6px;cursor:pointer;}
  .segsm button:hover{color:var(--ink);}
  .segsm button[aria-pressed="true"]{background:var(--panel);color:var(--ink);box-shadow:0 1px 2px rgba(0,0,0,.14);}

  .row:has(.ta){flex-wrap:wrap;}
  .ta{flex:1 1 100%;display:grid;gap:8px;}
  .ta textarea{width:100%;box-sizing:border-box;min-height:132px;resize:vertical;padding:10px 12px;
    border:1px solid var(--line);border-radius:9px;background:var(--panel-2);color:var(--ink);
    font:13px/1.55 ui-monospace,"Cascadia Mono",Consolas,monospace;}
  .ta textarea:focus{outline:none;border-color:var(--accent);box-shadow:0 0 0 3px var(--sel);}
  .ta__bar{display:flex;align-items:center;gap:12px;}
  .ta__said{flex:1;min-width:0;font-size:12px;color:var(--ink-2);}
  .mine{display:grid;gap:3px;}
  .mine div{font-size:12px;color:var(--ink-2);}
  .mine b{font-weight:600;color:var(--ink);font-family:ui-monospace,"Cascadia Mono",Consolas,monospace;}
  .note[hidden]{display:none;}
  .soon{
    font:600 10px/1 ui-monospace,Consolas,monospace;letter-spacing:.1em;text-transform:uppercase;
    color:var(--ink-3);border:1px solid var(--line);border-radius:5px;padding:4px 7px;flex:0 0 auto;
  }
  .about{display:grid;gap:10px;}
  .about div{display:flex;gap:16px;font-size:13.5px;}
  .about dt{width:150px;color:var(--ink-2);flex:0 0 auto;}
  .about dd{margin:0;font-weight:500;}
  code{font:400 12.5px/1.5 ui-monospace,Consolas,monospace;word-break:break-all;}
  /* A filesystem path in a description line. direction:rtl truncates from the FRONT, so a
     deep folder keeps the part you actually read — the folder's own name. */
  .path{
    display:block;font:400 12px/1.5 ui-monospace,Consolas,monospace;color:var(--ink-2);
    margin-top:3px;max-width:44ch;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;
    direction:rtl;text-align:left;
  }

  /* ── Updates ──────────────────────────────────────────────────────────────
     The build you are on, its milestones, what it brought, what is coming and every build
     before it. Orange and green only here: pre-release and latest. */
  :root{--warn:#B25000;--ok:#248A3D;}
  @media (prefers-color-scheme: dark){ :root{--warn:#FF9F0A;--ok:#30D158;} }
  .chip{
    font:600 10px/1 ui-monospace,Consolas,monospace;letter-spacing:.1em;text-transform:uppercase;
    color:var(--ink-2);border:1px solid var(--line);border-radius:5px;padding:4px 7px;white-space:nowrap;flex:0 0 auto;
  }
  .chip--code{color:var(--accent);border-color:color-mix(in srgb,var(--accent) 45%,transparent);}
  .chip--pre{color:var(--warn);border-color:color-mix(in srgb,var(--warn) 45%,transparent);}
  .chip--ok{color:var(--ok);border-color:color-mix(in srgb,var(--ok) 45%,transparent);}
  .hero{padding:22px 22px 8px;position:relative;overflow:hidden;}
  /* The dome, faint, behind the build name — the Settings mark at hero size. Sized so its
     base line ends above the milestone bar, never across it. */
  .hero__mark{position:absolute;right:-14px;top:-36px;width:168px;height:168px;opacity:.07;pointer-events:none;}
  .hero__kicker{font-size:11px;font-weight:600;letter-spacing:.07em;text-transform:uppercase;color:var(--ink-2);}
  .hero__title{display:flex;align-items:center;flex-wrap:wrap;gap:8px 10px;margin-top:8px;}
  .hero__title h2,.hero__build-title{margin:0;font-size:25px;line-height:1.15;font-weight:650;letter-spacing:-.024em;}
  .hero__name{margin-top:4px;font-size:15px;font-weight:500;}
  .hero__meta{margin-top:5px;font-size:12.5px;color:var(--ink-2);-webkit-user-select:text;user-select:text;}
  .hero__build{display:block;padding-bottom:14px;list-style:none;}
  summary.hero__build{cursor:pointer;}
  .hero__build::-webkit-details-marker{display:none;}
  .hero__build:focus-visible{outline:2px solid var(--accent);outline-offset:6px;border-radius:5px;}
  .hero__build > .hero__kicker,.hero__build > .hero__name,.hero__build > .hero__meta{display:block;}
  .hero__build .chip--code{display:inline-flex;align-items:center;gap:6px;}
  .hero__build:hover .chip--code{background:var(--sel);}
  .hero--build[open] > .hero__build{padding-bottom:0;}
  .hero--build[open] > .hero__build .bld__chev{transform:rotate(180deg);}
  /* M7: the Quik pane's title leans like the wordmark in Grant's loading screen. */
  #pane-quik .hero__title h2{font-style:italic;font-weight:800;letter-spacing:-.035em;}
  .bar{display:grid;gap:4px;margin-top:20px;}
  .bar i{height:6px;border-radius:99px;background:var(--fill-hover);}
  .bar i.done{background:var(--accent);}
  .bar i.next{background:color-mix(in srgb,var(--accent) 32%,transparent);}
  .bar__label{display:flex;justify-content:space-between;gap:16px;margin-top:9px;font-size:12px;color:var(--ink-2);}
  .bar__label b{color:var(--ink);font-weight:600;}
  .ms{margin:14px 0 0;padding:0;list-style:none;border-top:1px solid var(--line-soft);}
  .ms li{display:grid;grid-template-columns:22px 38px minmax(0,1fr) auto;align-items:start;gap:4px;padding:10px 0;font-size:13px;}
  .ms li > span{padding-top:1px;}
  .ms__t small{display:block;margin-top:2px;font-size:12px;line-height:1.45;color:var(--ink-2);font-weight:400;}
  .ms li.todo .ms__t small{color:var(--ink-3);}
  .ms li + li{border-top:1px solid var(--line-soft);}
  .ms__dot{width:14px;height:14px;border-radius:50%;border:1.5px solid var(--ink-3);display:grid;place-items:center;}
  .ms__dot svg{width:8px;height:8px;opacity:0;}
  .ms li.done .ms__dot{background:var(--accent);border-color:var(--accent);}
  .ms li.done .ms__dot svg{opacity:1;}
  .ms li.next .ms__dot{border-color:var(--accent);background:var(--accent);box-shadow:inset 0 0 0 2.5px var(--panel);}
  .ms__n{font:600 11px/1 ui-monospace,Consolas,monospace;color:var(--ink-2);}
  .ms li.todo .ms__t{color:var(--ink-2);}
  .ms__w{font-size:12px;color:var(--ink-2);white-space:nowrap;}
  .ms li.next .ms__w{color:var(--accent);font-weight:600;}
  h2.upd-h{font-size:13px;font-weight:600;color:var(--ink-2);margin:28px 2px 10px;letter-spacing:-.004em;}
  .notes{padding:2px 22px 20px;}
  .notes h3{margin:16px 0 8px;font-size:11px;font-weight:600;letter-spacing:.07em;text-transform:uppercase;color:var(--ink-2);}
  .notes h3.warn{color:var(--warn);}
  .notes ul{margin:0;padding:0;list-style:none;display:grid;gap:7px;}
  .notes li{position:relative;padding-left:15px;font-size:13.5px;line-height:1.5;-webkit-user-select:text;user-select:text;}
  .notes li::before{content:"";position:absolute;left:1px;top:.62em;width:5px;height:5px;border-radius:50%;background:var(--ink-3);}
  .notes li b{font-weight:600;}
  .notes kbd{
    font:500 11.5px/1 ui-monospace,Consolas,monospace;color:var(--ink);white-space:nowrap;
    padding:2px 5px;border:1px solid var(--line);border-bottom-width:2px;border-radius:5px;background:var(--fill);
  }
  .bld{margin-bottom:10px;}
  .bld__head{display:flex;align-items:center;gap:14px;padding:13px 18px;border-radius:12px;list-style:none;cursor:default;}
  .bld > summary::-webkit-details-marker{display:none;}
  .bld > summary:hover{background:var(--fill);}
  .bld[open] > summary{border-radius:12px 12px 0 0;}
  .bld__tile{
    width:42px;height:42px;border-radius:10px;flex:0 0 auto;display:grid;place-items:center;
    font:650 12px/1 ui-monospace,Consolas,monospace;color:var(--accent);background:var(--sel);
  }
  .bld--todo .bld__tile{background:transparent;border:1.5px dashed var(--line);color:var(--ink-2);}
  .bld__t{flex:1;min-width:0;}
  .bld__t b{display:block;font-size:14px;font-weight:600;}
  .bld__t span{display:block;font-size:12.5px;color:var(--ink-2);margin-top:1px;}
  .bld__when{font-size:12px;color:var(--ink-2);white-space:nowrap;}
  .bld__chev{width:10px;height:7px;opacity:.5;flex:0 0 auto;transition:transform 160ms cubic-bezier(.32,.72,0,1);}
  .bld[open] .bld__chev{transform:rotate(180deg);}
  .bld__body{padding:0 18px 16px 74px;}
  .bld__body > p{margin:0;font-size:13.5px;-webkit-user-select:text;user-select:text;}
  .bld__body .notes{padding:0;}
  .bits{display:flex;flex-wrap:wrap;gap:6px;margin-top:10px;}
  .bits span{font-size:12px;padding:4px 9px;border-radius:99px;background:var(--fill);color:var(--ink-2);}
  .upd-foot{margin:22px 2px 0;font-size:12.5px;}

  /* ── Storage Usage (M4.5) — one stacked bar, then a row per category ──────
     The eight colours are the data-viz reference palette's categorical slots in their fixed,
     CVD-validated order (validated against these panels: light #FFFFFF, dark #2C2C2E — all
     checks pass; three light slots are under 3:1, so every segment also has a visible label
     in the rows below). A colour belongs to its category, never to its rank. */
  :root{--st-app:#2a78d6;--st-collection:#eb6834;--st-sites:#1baf7a;--st-cache:#eda100;
        --st-yours:#e87ba4;--st-diagnostics:#008300;--st-secrets:#4a3aa7;--st-other:#e34948;}
  @media (prefers-color-scheme: dark){
    :root{--st-app:#3987e5;--st-collection:#d95926;--st-sites:#199e70;--st-cache:#c98500;
          --st-yours:#d55181;--st-diagnostics:#008300;--st-secrets:#9085e9;--st-other:#e66767;}
  }
  .st-hero{padding:18px 18px 16px;position:relative;}
  .st-cap{height:8px;border-radius:5px;background:var(--fill);overflow:hidden;margin:8px 0 2px;}
  .st-cap i{display:block;height:100%;border-radius:5px;background:var(--st-diagnostics,var(--accent));}
  .st-total{font-size:28px;font-weight:650;letter-spacing:-.022em;font-variant-numeric:tabular-nums;}
  .st-total small{font-size:14px;font-weight:500;color:var(--ink-2);margin-left:4px;}
  .st-sub{font-size:12.5px;color:var(--ink-2);margin-top:2px;}
  .st-bar{display:flex;gap:2px;height:14px;margin-top:16px;}
  .st-bar i{display:block;min-width:3px;height:100%;border-radius:2px;transform-origin:left center;
    transition:filter 120ms,opacity 120ms;animation:bar-in 620ms var(--m-ease) backwards;}
  .st-bar i:first-child{border-top-left-radius:4px;border-bottom-left-radius:4px;}
  .st-bar i:last-child{border-top-right-radius:4px;border-bottom-right-radius:4px;}
  .st-bar:hover i{opacity:.55;}
  .st-bar i:hover{opacity:1;filter:saturate(1.15);}
  .st-tip{position:absolute;pointer-events:none;background:var(--panel);border:1px solid var(--line);border-radius:8px;
    padding:7px 10px;font-size:12px;box-shadow:0 6px 20px rgba(0,0,0,.25);white-space:nowrap;z-index:5;}
  .st-tip b{display:block;font-weight:600;color:var(--ink);}
  .st-tip span{color:var(--ink-2);font-variant-numeric:tabular-nums;}
  .st-tip[hidden]{display:none;}
  /* M4.8: the share column is wider than it was — it carries a bar under the number now. */
  .st-cat > summary{display:grid;grid-template-columns:12px minmax(0,1fr) auto 68px 10px;align-items:center;gap:12px;
    padding:12px 18px;list-style:none;cursor:default;}
  .st-cat > summary::-webkit-details-marker{display:none;}
  .st-cat > summary:hover{background:var(--fill);}
  .st-cat + .st-cat{border-top:1px solid var(--line-soft);}
  .st-chip{width:12px;height:12px;border-radius:3px;}
  .st-name b{display:block;font-weight:500;font-size:14px;}
  .st-name span{display:block;font-size:12px;color:var(--ink-2);margin-top:1px;}
  .st-size{font-variant-numeric:tabular-nums;font-weight:600;text-align:right;white-space:nowrap;}
  .st-pct{font-variant-numeric:tabular-nums;color:var(--ink-2);font-size:12.5px;text-align:right;}
  /* M4.8 — the share as a bar under its own number, in that category's colour. */
  .st-pct b{display:block;font-weight:inherit;}
  .st-share{display:block;height:3px;border-radius:2px;margin-top:4px;background:var(--line-soft);overflow:hidden;}
  .st-share::after{content:"";display:block;height:100%;width:var(--w,0);background:var(--c,var(--accent));border-radius:2px;}
  .st-cat[open] .bld__chev{transform:rotate(180deg);}
  .st-body{padding:0 18px 14px 42px;font-size:12.5px;color:var(--ink-2);}
  .st-body p{margin:0 0 8px;}
  .st-parts{display:grid;gap:2px;margin-bottom:10px;}
  .st-parts div{display:flex;gap:12px;padding:5px 10px;border-radius:6px;background:var(--fill);}
  .st-parts b{flex:1;min-width:0;font-weight:500;color:var(--ink);overflow:hidden;text-overflow:ellipsis;white-space:nowrap;}
  .st-parts i{font-style:normal;font-variant-numeric:tabular-nums;white-space:nowrap;}
  .st-actions{display:flex;gap:8px;flex-wrap:wrap;}
  .st-empty{padding:16px 18px;color:var(--ink-2);font-size:13px;}
  .st-bar{gap:0;}
  .st-bar i{min-width:0;animation:none;}
  .st-live{display:flex;align-items:center;justify-content:space-between;gap:12px;margin-top:10px;color:var(--ink-2);font-size:12px;}
  .st-warning{color:var(--warn);}
  .live-facts{display:grid;grid-template-columns:minmax(0,1fr) auto;gap:5px 16px;margin:10px 0 14px;font-size:12px;}
  .live-facts dt{color:var(--ink-2);}
  .live-facts dd{margin:0;text-align:right;font-variant-numeric:tabular-nums;overflow-wrap:anywhere;}
  .live-facts dd,.st-parts i{color:var(--ink);}
  .live-heading{font-size:12px;font-weight:600;color:var(--ink);margin:12px 0 6px;}
  .st-cat > summary{cursor:pointer;}
  .st-cat > summary:focus-visible,.pf-entry > summary:focus-visible,.pf-card > summary:focus-visible{outline:2px solid var(--accent);outline-offset:-3px;border-radius:9px;}

  /* ── Performance (M4.5) — four live cards, then the details ─────────────── */
  .pf-cards{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));align-items:start;gap:10px;margin-bottom:18px;}
  @media (max-width:980px){.pf-cards{grid-template-columns:repeat(2,minmax(0,1fr));}}
  @media (max-width:720px){.pf-cards{grid-template-columns:minmax(0,1fr);}}
  .pf-card{background:var(--panel);border:1px solid var(--line-soft);border-radius:12px;padding:14px 14px 10px;min-width:0;}
  .pf-k{display:block;font-size:11px;font-weight:600;letter-spacing:.06em;text-transform:uppercase;color:var(--ink-2);}
  .pf-v{display:block;font-size:24px;font-weight:650;letter-spacing:-.02em;margin-top:6px;font-variant-numeric:tabular-nums;white-space:nowrap;}
  .pf-v small{font-size:13px;font-weight:500;color:var(--ink-2);margin-left:3px;}
  .pf-s{display:block;font-size:11.5px;color:var(--ink-2);margin-top:1px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;}
  .pf-spark{display:block;width:100%;height:34px;margin-top:8px;overflow:visible;}
  .pf-spark polyline{fill:none;stroke:var(--accent);stroke-width:1.6;stroke-linejoin:round;stroke-linecap:round;vector-effect:non-scaling-stroke;}
  .pf-spark polygon{fill:color-mix(in srgb,var(--accent) 14%,transparent);stroke:none;}
  .pf-table{padding:4px 0;}
  .pf-row{display:grid;grid-template-columns:minmax(0,1fr) 78px 62px 56px auto;align-items:center;gap:10px;padding:8px 18px;font-size:13px;}
  /* M4.6: the tabs table carries one more figure - what each tab has loaded. */
  #pf-tabs .pf-row{grid-template-columns:minmax(0,1fr) 78px 62px 56px 72px auto;}
  .pf-head .pf-num[data-sort]{cursor:pointer;}
  .pf-head .pf-num[data-sort]:hover{color:var(--ink);}
  .pf-head .pf-num[data-sort][data-on="true"]{color:var(--accent);}
  .pf-head .pf-num[data-sort][data-on="true"]::after{content:" ↓";font-size:10px;}

  /* ── M4.8: the processes table reads like Task Manager ───────────────────
     Every part of Aviary on its own line with its own figures, the tabs a page process is
     drawing nested under it, sortable by any column, and each number shaded by how busy it
     is - so the one that is working is the one that catches your eye. */
  #pf-procs .pf-row{grid-template-columns:minmax(0,1fr) 62px 78px 62px 56px 76px 64px;}
  #pf-procs .pf-row .btns{display:none;}
  /* The two extra columns go first when there is no room. The panel is much narrower than the
     window, so this breakpoint is deliberately low — at Grant's 1280 the full table fits. */
  @media (max-width:860px){
    #pf-procs .pf-row{grid-template-columns:minmax(0,1fr) 62px 78px 62px 56px;}
    #pf-procs .pf-row .pf-num.pf-opt{display:none;}
  }
  .pf-row.pf-kid{padding-left:40px;background:var(--fill);}
  .pf-row.pf-kid .pf-n b{font-weight:450;color:var(--ink-2);font-size:12.5px;}
  .pf-row.pf-kid .pf-n b::before{content:"└ ";color:var(--ink-3);}
  .pf-row.pf-tot{font-weight:650;}
  .pf-row.pf-tot .pf-n b{font-weight:650;}

  /* Task Manager's heat, in Aviary's palette: nothing until it is worth noticing. */
  .pf-num[data-heat="1"]{background:color-mix(in srgb,var(--accent) 10%,transparent);}
  .pf-num[data-heat="2"]{background:color-mix(in srgb,var(--accent) 20%,transparent);}
  .pf-num[data-heat="3"]{background:color-mix(in srgb,#e8833a 30%,transparent);}
  .pf-num[data-heat]{border-radius:5px;padding:2px 5px;margin:-2px -5px -2px 0;}
  .pf-row + .pf-row{border-top:1px solid var(--line-soft);}
  .pf-row.pf-head{font-size:11px;font-weight:600;letter-spacing:.05em;text-transform:uppercase;color:var(--ink-2);padding-top:10px;padding-bottom:6px;}
  .pf-row .pf-n{min-width:0;}
  .pf-row .pf-n b{display:block;font-weight:500;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;}
  .pf-row .pf-n span{display:block;font-size:11.5px;color:var(--ink-2);margin-top:1px;}
  .pf-row .pf-num{text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap;}
  .pf-row .btns{justify-content:flex-end;min-width:122px;}
  .pf-row .btns button{border:1px solid var(--line);background:var(--fill);color:var(--ink);font:500 12px/1 inherit;padding:6px 10px;border-radius:6px;cursor:default;}
  .pf-row .btns button:hover{background:var(--fill-hover);}
  .pf-pill{display:inline-block;font-size:10.5px;font-weight:600;padding:2px 6px;border-radius:5px;background:var(--fill);color:var(--ink-2);margin-left:6px;vertical-align:1px;}
  .pf-pill--on{color:var(--accent);background:var(--sel);}
  .pf-empty{padding:12px 18px;font-size:12.5px;color:var(--ink-2);}
  .pf-card > summary{list-style:none;cursor:pointer;}
  .pf-card > summary::-webkit-details-marker,.pf-entry > summary::-webkit-details-marker{display:none;}
  .pf-card .pf-k::after{content:' +';font-size:13px;}
  .pf-card[open] .pf-k::after{content:' −';}
  .pf-card .pf-detail{padding:10px 0 2px;margin-top:10px;border-top:1px solid var(--line-soft);font-size:12px;}
  .pf-spark .pf-trace{fill:none;stroke:var(--accent);stroke-width:1.6;stroke-linejoin:round;stroke-linecap:round;vector-effect:non-scaling-stroke;}
  .pf-spark .pf-area{fill:color-mix(in srgb,var(--accent) 14%,transparent);stroke:none;}
  .pf-entry + .pf-entry,.pf-entry + .pf-tot{border-top:1px solid var(--line-soft);}
  .pf-entry > summary{list-style:none;cursor:pointer;}
  .pf-entry > summary:hover,.pf-entry[open] > summary{background:var(--fill);}
  .pf-entry > summary .pf-n{position:relative;padding-left:14px;}
  .pf-entry > summary .pf-n::before{content:'';position:absolute;left:0;top:6px;width:5px;height:5px;border-right:1.5px solid var(--ink-2);border-bottom:1.5px solid var(--ink-2);transform:rotate(-45deg);}
  .pf-entry[open] > summary .pf-n::before{transform:rotate(45deg);}
  .pf-detail{padding:2px 18px 14px;font-size:12.5px;color:var(--ink-2);}
  .pf-detail p{margin:8px 0;}
  .pf-detail .st-actions{margin-top:12px;}
  .pf-head .pf-num button{border:0;padding:3px 0;background:transparent;color:inherit;font:inherit;cursor:pointer;}
  .pf-head .pf-num button[aria-pressed="true"]{color:var(--accent);}
  .pf-head .pf-num button[aria-pressed="true"]::after{content:' ↓';}
  #pf-tabs .pf-row{grid-template-columns:minmax(0,1fr) 78px 62px 56px 72px;}
  .pf-row .pf-n b,.pf-row .pf-n span{overflow-wrap:anywhere;}
  .pf-entry[open] .pf-n b{white-space:normal;}
  .pf-live{margin:0 2px 12px;color:var(--ink-2);font-size:12px;font-variant-numeric:tabular-nums;}
  .btn[aria-disabled="true"]{opacity:.55;cursor:wait;}

  /* ── Motion (Alpha Build 5 M4.5) ───────────────────────────────────────────
     <html data-motion> is "flight" (Smooth Flight — Classic's: quick ease-outs, no overshoot),
     "fluid" (Fluid — Prism 2's: a spring, drawn with linear()) or "off" (Reduce motion).
     The host sets it on load and again whenever the style changes (Motion.cs). */
  /* --m-x is Animation speed (M4.6): Calm stretches, Quick shortens, and every duration below
     is written through it, so one attribute on <html> changes the whole page's pace. */
  :root{--m-ease:cubic-bezier(.32,.72,0,1);--m-x:1;--m-dur:calc(200ms * var(--m-x));--m-pane:calc(240ms * var(--m-x));--m-rise:8px;interpolate-size:allow-keywords;}
  html[data-speed="calm"]{--m-x:1.5;}
  html[data-speed="quick"]{--m-x:.68;}
  html[data-speed="quik"]{--m-x:.35;}
  html[data-motion="fluid"]{--m-ease:linear(0, .006, .025 2.8%, .101 6.1%, .539 18.9%, .721 25.3%, .849 31.5%, .937 38.1%, .968 41.8%, .991 45.7%, 1.006 50.1%, 1.015 55%, 1.017 63.9%, 1.001);--m-dur:calc(360ms * var(--m-x));--m-pane:calc(420ms * var(--m-x));--m-rise:14px;}
  html[data-motion="off"] *,html[data-motion="off"] *::before,html[data-motion="off"] *::after{transition:none!important;animation:none!important;}
  @media (prefers-reduced-motion:reduce){*,*::before,*::after{transition:none!important;animation:none!important;}}
  /* The selection in the side menu is ONE pill that travels to the item you pick. */
  nav{position:relative;}
  nav button{position:relative;z-index:1;}
  nav button[aria-current="true"]{background:transparent;}
  .nav-pill{position:absolute;left:12px;right:12px;top:0;height:34px;border-radius:7px;background:var(--sel);
    pointer-events:none;z-index:0;transition:transform var(--m-dur) var(--m-ease),height var(--m-dur) var(--m-ease);}
  /* A pane arrives; its rows follow one after another. backwards, not both: once finished an
     animation must leave nothing behind, or every row keeps a stacking context and an open
     dropdown can end up under the row below it. */
  .pane.on{animation:pane-in var(--m-pane) var(--m-ease) backwards;}
  .pane.on .row,.pane.on .bld,.pane.on .hero,.pane.on h2.upd-h{animation:row-in var(--m-pane) var(--m-ease) backwards;animation-delay:calc(var(--i,0) * 16ms);}
  @keyframes pane-in{from{opacity:0;}to{opacity:1;}}
  @keyframes row-in{from{opacity:0;transform:translateY(var(--m-rise));}to{opacity:1;transform:none;}}
  /* Expanding details open and close rather than jump. */
  details.more::details-content,details.bld::details-content{height:0;overflow:clip;
    transition:height var(--m-dur) var(--m-ease),content-visibility var(--m-dur) allow-discrete;}
  details.more[open]::details-content,details.bld[open]::details-content{height:auto;}
  html[data-motion="fluid"] .sel__pop{animation:pop-fluid 340ms var(--m-ease);}
  @keyframes pop-fluid{from{opacity:0;transform:scale(.86) translateY(-8px);}to{opacity:1;transform:none;}}
  .sw,.sw::after{transition-timing-function:var(--m-ease);transition-duration:var(--m-dur);}
  /* Fluid: the knob stretches like gel while it is held. */
  html[data-motion="fluid"] .sw::after{transition-property:transform,width;}
  html[data-motion="fluid"] .sw:active::after{width:24px;}
  html[data-motion="fluid"] .sw[aria-checked="true"]:active::after{transform:translateX(10px);}
  .btn{transition:background-color 120ms,transform var(--m-dur) var(--m-ease);}
  .btn:active{transform:scale(.97);}
  html[data-motion="fluid"] .btn:active{transform:scale(.93);}
  /* The Updates milestone bar fills in, one milestone after another. */
  .bar i{transform-origin:left center;animation:bar-in 560ms var(--m-ease) backwards;animation-delay:calc(var(--i,0) * 45ms + 140ms);}
  @keyframes bar-in{from{transform:scaleX(0);}to{transform:none;}}
</style>
</head>
<body>
<nav id="nav">
  <div class="brand">
    <svg viewBox="0 0 24 24" fill="none">
      <path d="M3 20V12.6A9 9 0 0 1 21 12.6V20" stroke="var(--accent)" stroke-width="1.5" stroke-linecap="round"/>
      <path d="M12 3.6V20M7.6 5.1V20M16.4 5.1V20M3 14.4h18" stroke="var(--accent)" stroke-width=".9" stroke-linecap="round" opacity=".5"/>
      <path d="M2.2 20h19.6" stroke="var(--accent)" stroke-width="1.5" stroke-linecap="round"/>
    </svg>
    <b>Settings</b>
  </div>
</nav>
<main id="main"></main>

<script nonce="__AVIARY_NONCE__">
/*__AVIARY_SETTINGS__*/
/*__AVIARY_BUILD__*/
/*__AVIARY_PATHS__*/
/*__AVIARY_DIAG__*/
/*__AVIARY_LISTS__*/
/*__AVIARY_ENGINES__*/
/*__AVIARY_SECTION__*/
var SAVED = (typeof window.__aviarySettings === 'object' && window.__aviarySettings) || {};
/* M4.5: "Keep the lists up to date" was a switch and is now Off/Daily/Weekly. A value saved
   by the switch would otherwise draw as "true", which is not one of the choices. */
if (SAVED.listsAutoUpdate === 'true') { SAVED.listsAutoUpdate = 'Weekly'; }
else if (SAVED.listsAutoUpdate === 'false') { SAVED.listsAutoUpdate = 'Off'; }
/* How this page moves (Motion.cs): the host re-sets it whenever the style changes. */
document.documentElement.dataset.motion = window.__aviaryMotion || 'flight';
document.documentElement.dataset.speed = window.__aviarySpeed || 'standard';
/* Show keyboard focus clearly (M4.5): the host sets this, and the ring below follows it. */
if (window.__aviaryFocusRing) { document.documentElement.dataset.focus = 'clear'; }
/* What the running engine STARTED with, for the switches that only apply at launch. */
var LAUNCH = (typeof window.__aviaryLaunch === 'object' && window.__aviaryLaunch) || {};
/* M6 stage 5: ...and for the launch-time CHOICES (Auto-Play, Preferred language, Minimum font size). */
var LAUNCH_TEXT = (typeof window.__aviaryLaunchText === 'object' && window.__aviaryLaunchText) || {};
/* M7 "Super Quik": whether THIS launch runs Quik (Quik.cs). Its options are locked until it does. */
var QUIK = (typeof window.__aviaryQuik === 'object' && window.__aviaryQuik) || {on:false};
var PATHS = (typeof window.__aviaryPaths === 'object' && window.__aviaryPaths) || {};
var DIAG = (typeof window.__aviaryDiag === 'object' && window.__aviaryDiag) || {};
/* The ad blocker's filter lists: versions, dates, counts, the last check (Shields, M3). */
var LISTS = (typeof window.__aviaryLists === 'object' && window.__aviaryLists) || {};
/* The search engines and which can suggest (M4) — SearchEngines.cs, the table the address bar uses. */
var ENGINES = (Array.isArray(window.__aviaryEngines) && window.__aviaryEngines.length)
  ? window.__aviaryEngines : [{name:'DuckDuckGo', suggests:true}];
var RENDERED = {};
var BUILD = (typeof window.__aviaryBuild === 'object' && window.__aviaryBuild) ||
            {version:'?', channel:'?', phaseLabel:'?', phaseNumber:0, names:{}, codes:{}};
/* Rows are gated on the last SHIPPED phase, not the one in progress — see BuildInfo. */
var PHASE = BUILD.phaseShipped | 0;
/* Phases ARE builds: 1–5 are Alpha Build 1–5, 6 and 7 Beta Build 1 and 2. The names come
   from BuildInfo, so this page never re-derives the numbering. */
function nameOf(p){ return (BUILD.names && BUILD.names[p]) || ('Build ' + p); }
function codeOf(p){ return (BUILD.codes && BUILD.codes[p]) || String(p); }
/* The build you are ON can be a Beta Prep (BuildInfo.PrepNumber), which sits in phase 5 but has its own name
   and code; an UPDATES entry with a `prep` number is one. Everything else is its phase's build. */
function buildName(){ return BUILD.buildName || nameOf(BUILD.phaseNumber); }
function buildCode(){ return BUILD.buildCode || codeOf(BUILD.phaseNumber); }
function entryName(u){ return u.prep ? 'Beta Prep ' + u.prep : nameOf(u.phase); }
function entryCode(u){ return u.prep ? 'BP' + u.prep : codeOf(u.phase); }
function esc(s){
  return String(s).replace(/[&<>"]/g, function(c){ return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]; });
}

/* Every keyed control's LITERAL default, collected as the page renders and posted up once
   at the end. The host writes back only the keys it has never seen, which is what makes a
   control that saves-but-does-not-reload impossible: registration is a side effect of
   rendering, not a list somebody has to remember to edit. */
var SEED = {};

function lineCount(v){
  var s = String(v == null ? '' : v);
  return s.trim() ? s.replace(/\r\n/g, '\n').split('\n').length : 0;
}
function saved(key, fallback){
  if (!(key in SAVED)) { return fallback; }
  var v = SAVED[key];
  if (v === 'true') { return true; }
  if (v === 'false') { return false; }
  return v;
}
/* Every message carries this page's secret (injected with the settings), which the host
   checks — its handler outlives this page if the tab is navigated to a website. */
function post(o){ try { o.token = window.__aviaryToken || ''; window.chrome.webview.postMessage(JSON.stringify(o)); } catch(e){} }
function sendSetting(k, v){ post({type:'setting', key:k, value:v}); }
function sendCommand(n){ post({type:'command', name:n}); }
var ICON = {
  quik:'<svg viewBox="0 0 16 16" fill="none"><path d="M9.2 1.8 3.4 9h4.2l-.8 5.2L12.6 7H8.4l.8-5.2Z" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round"/></svg>',
  start:'<svg viewBox="0 0 16 16" fill="none"><path d="M2.5 8.6 8 3.4l5.5 5.2M4 7.6V13h8V7.6" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/></svg>',
  look:'<svg viewBox="0 0 16 16" fill="none"><circle cx="8" cy="8" r="5.8" stroke="currentColor" stroke-width="1.4"/><path d="M8 2.2v11.6" stroke="currentColor" stroke-width="1.4"/></svg>',
  content:'<svg viewBox="0 0 16 16" fill="none"><rect x="2.2" y="3" width="11.6" height="10" rx="2" stroke="currentColor" stroke-width="1.4"/><path d="M2.2 6.2h11.6" stroke="currentColor" stroke-width="1.4"/></svg>',
  privacy:'<svg viewBox="0 0 16 16" fill="none"><rect x="3.4" y="7" width="9.2" height="6.6" rx="1.6" stroke="currentColor" stroke-width="1.4"/><path d="M5.4 7V5.2a2.6 2.6 0 0 1 5.2 0V7" stroke="currentColor" stroke-width="1.4"/></svg>',
  shields:'<svg viewBox="0 0 16 16" fill="none"><path d="M8 1.8 3.2 3.8v3.9c0 3 2 5.6 4.8 6.4 2.8-.8 4.8-3.4 4.8-6.4V3.8Z" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round"/><path d="m5.9 8.1 1.5 1.5 2.8-3" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" stroke-linejoin="round"/></svg>',
  enclave:'<svg viewBox="0 0 16 16" fill="none"><path d="M8 1.8 3.2 3.8v3.9c0 3 2 5.6 4.8 6.4 2.8-.8 4.8-3.4 4.8-6.4V3.8Z" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round"/><circle cx="8" cy="7" r="1.5" stroke="currentColor" stroke-width="1.3"/><path d="M8 8.6v2" stroke="currentColor" stroke-width="1.3" stroke-linecap="round"/></svg>',
  search:'<svg viewBox="0 0 16 16" fill="none"><circle cx="7.2" cy="7.2" r="4.4" stroke="currentColor" stroke-width="1.4"/><path d="m10.6 10.6 2.8 2.8" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/></svg>',
  ext:'<svg viewBox="0 0 16 16" fill="none"><path d="M6 2.6h4v2a1.4 1.4 0 0 0 2.8 0h.6v10.2H2.6V4.6h.6a1.4 1.4 0 0 0 2.8 0Z" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round"/></svg>',
  autofill:'<svg viewBox="0 0 16 16" fill="none"><rect x="2.2" y="4" width="11.6" height="8" rx="2" stroke="currentColor" stroke-width="1.4"/><path d="M5 8h6" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/></svg>',
  lang:'<svg viewBox="0 0 16 16" fill="none"><circle cx="8" cy="8" r="5.8" stroke="currentColor" stroke-width="1.4"/><path d="M2.4 8h11.2M8 2.2c3 3.4 3 8.2 0 11.6-3-3.4-3-8.2 0-11.6Z" stroke="currentColor" stroke-width="1.3"/></svg>',
  down:'<svg viewBox="0 0 16 16" fill="none"><path d="M8 2.6v7M5.4 7l2.6 2.6L10.6 7" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/><path d="M2.8 11.6v.8a1.4 1.4 0 0 0 1.4 1.4h7.6a1.4 1.4 0 0 0 1.4-1.4v-.8" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/></svg>',
  access:'<svg viewBox="0 0 16 16" fill="none"><circle cx="8" cy="8" r="5.8" stroke="currentColor" stroke-width="1.4"/><circle cx="8" cy="5.4" r="1" fill="currentColor"/><path d="M5.4 7.6h5.2M8 7.6v4M6.2 13l1.8-2.4L9.8 13" stroke="currentColor" stroke-width="1.3" stroke-linecap="round"/></svg>',
  system:'<svg viewBox="0 0 16 16" fill="none"><circle cx="8" cy="8" r="2.2" stroke="currentColor" stroke-width="1.4"/><path d="M8 1.6v2M8 12.4v2M1.6 8h2M12.4 8h2M3.5 3.5l1.4 1.4M11.1 11.1l1.4 1.4M12.5 3.5l-1.4 1.4M4.9 11.1l-1.4 1.4" stroke="currentColor" stroke-width="1.3" stroke-linecap="round"/></svg>',
  reset:'<svg viewBox="0 0 16 16" fill="none"><path d="M13.4 8a5.4 5.4 0 1 1-1.6-3.8" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/><path d="M13 2.4v3.2H9.8" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/></svg>',
  updates:'<svg viewBox="0 0 16 16" fill="none"><path d="M7.2 2.4c.5 3 2 4.5 5 5-3 .5-4.5 2-5 5-.5-3-2-4.5-5-5 3-.5 4.5-2 5-5Z" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"/><path d="M12.6 1.8v2.6M11.3 3.1h2.6" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"/></svg>',
  storage:'<svg viewBox="0 0 16 16" fill="none"><ellipse cx="8" cy="4.4" rx="5.2" ry="1.9" stroke="currentColor" stroke-width="1.3"/><path d="M2.8 4.4v7.2c0 1.05 2.33 1.9 5.2 1.9s5.2-.85 5.2-1.9V4.4M2.8 8c0 1.05 2.33 1.9 5.2 1.9s5.2-.85 5.2-1.9" stroke="currentColor" stroke-width="1.3"/></svg>',
  safety:'<svg viewBox="0 0 16 16" fill="none"><path d="M8 1.8 13.2 3.8v3.9c0 3.1-2.1 5.4-5.2 6.5-3.1-1.1-5.2-3.4-5.2-6.5V3.8L8 1.8Z" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"/><path d="m5.6 8 1.7 1.7 3.2-3.4" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" stroke-linejoin="round"/></svg>',
  news:'<svg viewBox="0 0 16 16" fill="none"><rect x="2.2" y="3" width="11.6" height="10" rx="1.6" stroke="currentColor" stroke-width="1.3"/><path d="M4.6 8.6h6.8M4.6 10.8h6.8" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"/><rect x="4.4" y="5" width="4.2" height="1.9" rx=".5" fill="currentColor"/></svg>',
  experimental:'<svg viewBox="0 0 16 16" fill="none"><path d="M6.3 2.2h3.4M6.9 2.2v4L3.3 12.3a1 1 0 0 0 .9 1.5h7.6a1 1 0 0 0 .9-1.5L9.1 6.2v-4" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/><path d="M4.7 10.2h6.6" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"/></svg>',
  perf:'<svg viewBox="0 0 16 16" fill="none"><path d="M2.6 11.4a5.6 5.6 0 1 1 10.8 0" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/><path d="m8 9.6 2.6-3.4" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/><circle cx="8" cy="9.8" r=".9" fill="currentColor"/></svg>',
  about:'<svg viewBox="0 0 16 16" fill="none"><circle cx="8" cy="8" r="5.8" stroke="currentColor" stroke-width="1.4"/><path d="M8 7.2v4" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/><circle cx="8" cy="4.9" r=".9" fill="currentColor"/></svg>',
  legal:'<svg viewBox="0 0 16 16" fill="none"><path d="M4.2 1.9h5.2l2.6 2.6v9.6H4.2Z" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"/><path d="M9.2 2v2.8H12M6.2 7.6h3.8M6.2 9.8h3.8M6.2 12h2.4" stroke="currentColor" stroke-width="1.2" stroke-linecap="round" stroke-linejoin="round"/></svg>'
};

/* ══ UPDATES — every build, oldest first ════════════════════════════════════
   What each build brought, in plain words. The STATE of a build — shipped, the one you are
   on, planned — is never written here: it comes from the injected BUILD, the same way the
   row badges do, so this page cannot go on calling a finished build "in progress". Only
   history is written by hand, and history does not go stale.

   Add a build's notes when it ships; bump BuildInfo.MilestonesDone when a milestone does. A Beta Prep is an
   entry with `prep:N`, placed after the build it follows; BuildInfo.PrepNumber says which one you are on, and
   the entries before it appear under Earlier builds. */
var UPDATES = [
  { phase:1, name:'The shell', when:'6 Sep 2026',
    summary:'A window that launches and browses — the frame everything since is built inside.',
    notes:[
      {h:'Window', items:[
        'Windows 11’s Mica backdrop and rounded corners, with an extended title bar and the real Windows caption buttons',
        'Back, forward, reload and home, and an address bar'
      ]},
      {h:'Browsing', items:[
        'Browses the real web on Microsoft’s WebView2 engine',
        'Introduces itself as Safari from the very first page, so sites serve their Safari versions'
      ]}
    ]},
  { phase:2, name:'Tabs and settings', when:'6 Sep 2026',
    summary:'Tabs the way Safari draws them, and a Settings page for every later feature to live in.',
    notes:[
      {h:'Tabs', items:[
        'Tabs share the whole width of the strip, as Safari’s do',
        'A tab’s icon turns into its close button when you point at it',
        'Every tab keeps its own history, without each one starting its own copy of the browser',
        'New tab, close tab, address bar and next tab: <kbd>Ctrl+T</kbd> <kbd>Ctrl+W</kbd> <kbd>Ctrl+L</kbd> <kbd>Ctrl+Tab</kbd>'
      ]},
      {h:'Settings', items:[
        'An app menu, and Settings in thirteen sections — every row either works or says which build it arrives in'
      ]}
    ]},
  { phase:3, name:'Theming and features', when:'6 Sep 2026',
    summary:'Both Safari looks, switching while you browse, and the first quarter of the features.',
    notes:[
      {h:'Looks', items:[
        '<b>Classic</b> (solid, in the manner of Safari 15 to 18) and <b>Prism 2</b> (floating glass, in the manner of Safari 26), switched live — Aviary opens with whichever you left it on',
        'Light and dark follow Windows, and both looks have a high-contrast palette',
        'Prism 2 is see-through enough to let Windows’ Mica show',
        'Aviary’s own dropdowns — the Windows ones drew white boxes in dark mode'
      ]},
      {h:'Features', items:[
        'Ad and tracker blocking',
        'Find in page, downloads and a favourites bar',
        'Drag tabs to put them in a different order',
        'Memory saver for tabs in the background'
      ]}
    ]},
  { phase:4, name:'Safari features', when:'7 Sep 2026',
    summary:'The build that turned a window into a browser.',
    notes:[
      {h:'New', items:[
        '<b>The Start Page</b>: Favourites, Frequently Visited, your Reading List and a Privacy Report, with a Customise button',
        '<b>The sidebar</b>: tabs, bookmarks, Reading List and history in one panel — and tabs down the side if you like',
        '<b>Reader</b>, from the “Aa” button in the address field, with nine fonts and four backgrounds',
        'Every site’s real icon, everywhere, kept on disk',
        'The Smart Search Field: suggestions from your own history and favourites as you type',
        'History, the Reading List and pinned tabs',
        'Aviary’s own right-click menus, page zoom, and a reload button that becomes stop while a page loads',
        'Clear browsing data',
        'Shortcuts for tabs by number, history, downloads, adding to the Reading List, the sidebar and Reader: <kbd>Ctrl+1</kbd>–<kbd>9</kbd> <kbd>Ctrl+H</kbd> <kbd>Ctrl+J</kbd> <kbd>Ctrl+Shift+D</kbd> <kbd>Ctrl+Shift+L</kbd> <kbd>Ctrl+Shift+R</kbd>'
      ]},
      {h:'Moved to Alpha Build 5', items:[
        'The download progress ring and tab groups, rather than shipping either half-built'
      ]}
    ]},
  { phase:5, name:'The Long Run', when:'21 Oct 2026',
    summary:'The last alpha — Brave-inspired, and built so that every privacy switch really does what it says.',
    short:'Shields, the Collection and Smooth Flight — now joined by Quik, in Beta: prepared new tabs, an earlier engine start and optional Quik Labs. The news section is called Bird News.',
    /* `n` is the milestone's own label: M2.5 was added between M2 and M3 on 13 Sep (Grant's
       "middle update"), so labels are written, not counted. `d` says what it is in plain words. */
    milestones:[
      {n:'M0', t:'Loose ends from Alpha Build 4', when:'10 Sep',
       d:'Everything Alpha Build 4 had only ever compiled was tried in the running app, and the six things that were broken got fixed.'},
      {n:'M1', t:'The diagnostics folder', when:'11 Sep',
       d:'An opt-in record of what Aviary does, kept on this computer, so problems get found and every later change can be measured.'},
      {n:'M2', t:'Every privacy switch made real', when:'13 Sep',
       d:'Each privacy setting genuinely does what it says — cookies, tracking, HTTPS, the private window — tested with the switch on and off.'},
      {n:'M2.5', t:'The Collection', when:'13 Sep',
       d:'The middle update: Grant’s own projects — the whole Wally series and the rest — brought inside Aviary to run offline, with landing pages for the ones a browser can’t run, and room for 500 MB of diagnostics.'},
      {n:'M3', t:'An ad blocker you control site by site', when:'13 Sep',
       d:'A real filter-list blocker built on EasyList and EasyPrivacy, with a shield for every site so you decide where it steps back.'},
      {n:'M4', t:'Brave Search and more safe search engines', when:'14 Sep',
       d:'Brave Search, Mojeek and Ecosia join the list, and suggestions from the engine stay off unless you want them.'},
      {n:'M4.5', t:'Smooth Flight', when:'20 Sep',
       d:'The second middle update: Aviary learns to move. Classic gets Smooth Flight and Prism 2 gets Fluid, each look with its own way of moving; the ad blocker gets four lists, a setting of its own for every site and rules you can write yourself; and Settings gains live Performance and Storage Usage pages, more accessibility, and the two idle freezes explained.'},
      {n:'M4.6', t:'Smooth Fix', when:'20 Sep',
       d:'The third middle update: full screen learns to move, every animation gets a speed of its own, Prism 2 decides where the window buttons sit, Storage and Performance go deeper, tabs gain four choices of their own — and Aviary finally has an icon.'},
      {n:'M4.7', t:'Immediate Fix', when:'21 Sep',
       d:'The menus work again. The arrival M4.6 gave every menu was landing on the wrong part of it, so a menu looked right and answered nothing you clicked — the app menu, Settings and the Collection with it.'},
      {n:'M4.8', t:'A Iconic Fix', when:'21 Sep',
       d:'The app icon really changes the taskbar now, and the row shows you which tile you are on. Performance reads like Task Manager — every part of Aviary on its own line, with the tabs it draws under it. Memory saver stops hinting and starts handing memory back: an idle tab goes to sleep and wakes when you click it.'},
      {n:'M4.9', t:'Bird News', when:'24 Sep',
       d:'Live news from the world and the Philippines on the Start Page, and five things from Brave, Safari and Chrome. Ctrl+Shift+A searches your open tabs. Any site can be set to be forgotten — when you close its last tab, or five minutes, an hour or a day after. Safety Check gathers everything that could be safer into one page, with a button to fix each one. The Start Page gets six backgrounds, five of them drawn by Aviary in whichever look you are using, and the sixth your own picture. Right-click any video for picture in picture. Memory saver becomes four modes, and improvement data gets 700 MB and collects everything but secrets.'},
      {n:'M5', t:'The download progress ring and tab groups', when:'25 Sep',
       d:'Safari’s download ring, which fills as your files arrive and bounces when the last one lands, over a downloads list that remembers — cleared on the schedule you choose. Aviary can ask where to save each file, a finished download can be dragged out onto the desktop, and a downloaded program asks before it opens. Ctrl-click and the middle button open a link behind the page you are on, Shift-click in a window of its own. And tab groups: named sets of tabs you put away and bring back, from the sidebar or the button beside it.'},
      {n:'M6', t:'The Experimental menu, in plain English', when:'26 Sep',
       d:'Twenty unfinished features to try in Settings → Experimental, each explained in everyday words with what might happen — and not one of them can make Aviary less safe. If Aviary stops soon after you change one, the next launch switches them all off and asks. And the last four settings that only promised now work: hardware acceleration, Auto-Play, your preferred language and a minimum font size.'},
      {n:'M7', t:'Super Quik', when:'20 Oct',
       d:'<b>Quik</b>, in Beta: an earlier engine start, prepared new tabs, a fourth animation speed and optional Quik Labs. Picture in picture works through player overlays and from Aa, background choices and the Forgetful list stay in sync, and Birds News is now <b>Bird News</b>.'},
      {n:'M8', t:'Faster and smoother — and measured', when:'20 Oct',
       d:'Changing looks keeps your tabs and Start Pages in place. Finished animations let go of their controls, tabs show loading and audio, each tab can be muted, and empty Downloads explains what belongs there. Measured, with the remaining stalls recorded.'},
      {n:'M9', t:'Getting ready for Beta Build 1', when:'21 Oct',
       d:'A home on GitHub with verified automatic Windows builds, checked ZIP packages and finished release notes. Personal Collection projects stay out of the public build.'}
    ],
    notes:[
      {h:'Settings, live and clearer — 21 October 2026', items:[
        '<b>Performance details stay open as readings change.</b> Expand a memory, processor or graphics card, a tab or a process for its measurements and what they mean. Sorting works from the keyboard and adds no samples to the graphs',
        '<b>More accurate readings.</b> CPU uses the real elapsed interval; graphics counts Aviary’s own processes and its busiest physical engine. Unavailable readings are shown as missing, shared renderer figures are identified, and separate process peaks are explained',
        '<b>Live Storage Usage.</b> Counts refresh while the page is visible, with time between scans to limit their cost. Expanded categories keep their place and show exact content and allocated byte counts. Partial scans, estimates, shared site data and excluded folders are explained',
        '<b>Less work while you are elsewhere.</b> Measurements pause when you leave their page, hidden tabs stop polling, and closed Performance details are filled only when you open them'
      ]},
      {h:'Ready for the next build — M9 · 21 October 2026', items:[
        '<b>Alpha Build 5 is complete.</b> All sixteen milestones of The Long Run are finished. Quik remains in Beta, with its measured limits explained in Settings',
        '<b>Automatic Windows builds on GitHub.</b> The first build and the build with the pinned Windows App SDK both passed their checks and package verification',
        '<b>Checked ZIP packages.</b> Keep the extracted Aviary folder together. Public builds include the Collection catalog and landing pages; personal projects stay in the local copy, and unavailable exhibits say Not in this copy',
        '<b>Still ahead.</b> Aviary is unsigned, with an installer and automatic updates planned for beta. Some operations still exceed the 50 ms target. macOS support comes later'
      ]},
      {h:'Measured polish — M8 · 20 October 2026', items:[
        '<b>Look switches keep the page.</b> Start Pages change palette without reloading, and tab buttons keep their identity. Warm look changes with 22 open tabs measured 24–25 ms on the test PC',
        '<b>Less retained UI.</b> Finished favicon and hover fades release their controls, and reveal animations use weak keys. Diagnostics records the active fade counts',
        '<b>Loading and sound.</b> A loading ring replaces the favicon while a page loads, unless motion is reduced. A sound button mutes just that tab, including background and pinned tabs, and its manual choice survives automatic background muting',
        '<b>Limits remain.</b> The first Prism 2 switch measured 76 ms in one two-tab run, and rapid tab creation can still stall. Working-set savings from Memory saver do not mean every private allocation is released'
      ]},
      {h:'Super Quik — M7 · 20 October 2026', items:[
        '<b>Quik, in Beta</b>, has its own section in Settings. Switch it on and restart Aviary; its first launch plays the loading screen once, muted, with Skip',
        '<b>A head start for the engine</b> while the window is built, with tab setup requests sent together. A Start Page can appear before website appearance scripts are registered',
        '<b>Keep a new tab ready</b> prepares one Start Page in advance. <b>Quik Labs</b> can prepare a second for two quick opens. Each prepared page uses extra memory; links and copied-page tabs use the ordinary path',
        '<b>Keep recent tabs awake</b> gives tabs used in the last 30 minutes more time before Memory saver sleeps them. <b>Quik</b> animation speed is available in Quik’s section',
        '<b>Picture in picture</b> can find a video underneath player controls. The <b>Aa</b> menu also offers it for a playing video the page allows Aviary to reach',
        '<b>Background choices in Settings</b> now use the same chooser as the Start Page. Cancelling restores the saved choice, and choosing a drawn background removes the copied picture',
        '<b>The Forgetful sites list updates while it is open</b> when a site is forgotten or reopened',
        '<b>Birds News is now Bird News</b> throughout Aviary'
      ]},
      {h:'Search', items:[
        '<b>Brave Search</b>, <b>Mojeek</b> and <b>Ecosia</b> join DuckDuckGo, Startpage, Bing and Google in Settings → Search engine. DuckDuckGo is still where Aviary starts',
        '<b>Suggestions from your search engine</b> as you type — off until you switch them on, and only ever sent to the engine you chose. Never from a private window, and never a web address',
        'Changing your search engine switches its suggestions off again, so a new engine hears nothing until you say so',
        'The right-click “Search … for” and the private window always use the engine you have chosen'
      ]},
      {h:'Shields — the ad blocker', items:[
        '<b>A real ad blocker.</b> EasyList and EasyPrivacy — the lists behind most ad blockers — stop ads and trackers before they load, so they never learn you were there',
        'The <b>shield in the toolbar</b> shows how many were stopped on the page you are on, and where from, and switches Shields off for a site that doesn’t work with them',
        '<b>Standard or Strict.</b> Standard stops what other companies load into a page. Strict also stops what a site runs itself, and warns you before opening a site that exists only to serve ads or track people',
        'The empty spaces ads leave are hidden too — inside frames as well',
        '“Update now” fetches the newest lists; a weekly refresh can do it for you, off until you switch it on',
        'A new <b>Shields</b> page in Settings, with every site you’ve switched Shields off for'
      ]},
      {h:'Smooth Flight — the way Aviary moves', items:[
        '<b>Each look moves its own way.</b> Classic gets <b>Smooth Flight</b>: quick, straight and calm, in the manner of Safari 15–18. Prism 2 gets <b>Fluid</b>: springy and gel-like, in the manner of Safari 26. Appearance → <b>Animation style</b> can pin either one to both looks',
        '<b>Tabs move now.</b> The selected tab’s background glides to the one you pick — or stretches toward it and settles, in Fluid. Opening and closing a tab grows and shrinks it, and the rest close the gap instead of jumping',
        'The sidebar glides open, panes cross-fade, menus and popovers arrive with a short fade and scale, and Aviary’s panels slide in',
        'A thin line runs along the address bar while a page loads, the reload icon turns into stop, and the shield’s number pops when something is stopped',
        'The bars dim a little when Aviary is not the window you are using, as Safari’s do',
        'Settings and the Start Page move too: panes slide, the selection pill glides down the menu, rows arrive one after another, sections unfold, and the Privacy Report’s numbers count up',
        '<b>Reduce motion</b> in Accessibility turns every one of these off — and now tells websites as well, so their own animations stop',
        'None of it is drawn by the part of Aviary that handles your clicks, so nothing here can make the browser slower to answer'
      ]},
      {h:'Shields — more of it, and more of it yours', items:[
        '<b>Two more lists</b>, off until you switch them on: <b>Cookie notices</b>, which hides the “we value your privacy” banners, and <b>Social widgets</b>, which stops Like and Share buttons reporting the page you are on',
        '<b>Every site can have its own setting</b> — Off, Standard or Strict — from the shield in the toolbar, with the whole list of them in Settings and a way back to the default',
        '<b>My filters</b>: write your own rules, in the same syntax as the lists. Aviary says which lines it cannot use, and — until M4.9 — what you wrote was never recorded in improvement data',
        '<b>What Shields stopped</b>: this session, the last seven days and all time, with the trackers and sites at the top of each, and a way to start the count again',
        'The shield’s popover now lists <b>what it stopped on this page</b>, address by address, with the rule that caught each one',
        'New switches: hide the spaces ads leave, show the number on the shield, and Strict’s warning page — each its own choice. Updating can be Off, Daily or Weekly, and “Use the shipped lists” puts the downloads back',
        'Each list now says how many rules it brought, how many lines Aviary skipped, whose list it is and under which licence'
      ]},
      {h:'Settings — two new pages', items:[
        '<b>Storage Usage</b>, under Updates: everything Aviary keeps on this computer, sorted into what it is — the program, the Collection, website data, cached files, your Aviary data, filter lists, improvement data and crash reports — measured from the files themselves, so the parts add up to the whole',
        '<b>Performance</b>: what Aviary is using right now — memory, processor and graphics card, for the browser and every part of its engine, with a line per tab, the same figures Windows’ Task Manager shows. It only measures while you are looking at it, and records nothing',
        'Both pages say what measuring itself costs, so watching cannot quietly hide its own weight'
      ]},
      {h:'Accessibility', items:[
        '<b>Text size for Aviary’s own pages</b> — Settings and the Start Page — apart from the zoom you set for websites',
        '<b>Underline links on websites</b>, for the many sites that mark links with colour alone',
        '<b>Show keyboard focus clearly</b>: a thick ring in the accent colour around whatever the keyboard is on, in Aviary and on its own pages, and never when you click',
        '<b>Every keyboard shortcut</b>, listed in one place — the same list the browser itself reads',
        'Named for later, with the build each is due in: a minimum font size, reading pages aloud, a larger toolbar, and colour filters'
      ]},
      {h:'Tabs and windows', items:[
        '<b>Aviary asks before closing a window with several tabs</b>, and says how many are open. Private windows never ask',
        '<b>When the last tab closes</b> you can keep the window and get the Start Page, instead of the window closing',
        '<b>Where a new tab goes</b> — right after the one you are on, as Safari does, or at the end',
        '<b>A new tab can start on the page you are already looking at</b>, which is the quick way to open two of something side by side',
        '<b>The middle mouse button closes a tab</b>',
        '<b>The close cross</b> can be always there, only when you point at a tab, or never'
      ]},
      {h:'Smooth Fix — the last things that did not move', items:[
        '<b>Full screen moves now.</b> Going in, the toolbar and tabs lift away and the window changes on the last frame of that; coming out, the page stays while the chrome settles back down. Windows’ own presenter still takes about a tenth of a second in the middle, and Aviary now spends that time where nothing is on screen to stutter',
        '<b>Animation speed</b> — Calm, Standard or Quick — one choice that changes the pace of the whole browser, its own pages included',
        '<b>Menus and popovers grow out of the button</b> that opened them',
        '<b>A gleam follows your pointer</b> along the glass, in Prism 2 with Fluid motion',
        '<b>Window buttons</b>, for Prism 2: leave the bar floating, run it up into the corner so Windows’ three buttons sit on the glass, or line the bar up with them. Snap Layouts keep working either way — they stay Windows’ own buttons'
      ]},
      {h:'Storage Usage, deeper', items:[
        '<b>Which sites keep their own store</b>, and how much of what sites keep is in the databases they all share — said plainly rather than split by guesswork',
        '<b>The compiled graphics shaders can be cleared</b>, at the next launch: the engine holds them open from the moment it starts, so that is the only honest moment to do it',
        '<b>Improvement data against its 650 MB</b>, drawn as a bar',
        'The page keeps itself current while you are looking at it'
      ]},
      {h:'Performance, more exactly', items:[
        '<b>What each tab has loaded</b> — counted only while this page is open, and only what the sites declared',
        '<b>The graphics card by the kind of work</b>: drawing, video, moving data',
        '<b>Memory in full</b>: what is in use, what Aviary has asked Windows for, and the most it has ever held at once',
        '<b>Sort the tabs</b> by memory, processor or data, and <b>choose how often</b> Aviary measures — every 1, 2 or 5 seconds'
      ]},
      {h:'Downloads', items:[
        '<b>The download ring.</b> The toolbar’s download button fills as your files arrive — one ring for all of them together — turns while a site hasn’t said how big a file is, and bounces once when the last one lands. It stays hidden until there is something in the list, as Safari’s does',
        '<b>A list that remembers.</b> Every download with its own file icon, how far along it is and how long is left. Double-click or Enter opens a file, the magnifier shows it in its folder, Stop and ↻ do what they say, and right-click has the rest. <kbd>Ctrl+J</kbd> or <kbd>Ctrl+Alt+L</kbd> opens it',
        '<b>Remove download list items</b> — after one day, when Aviary quits, as soon as a download succeeds, or only when you say. Only the list is cleared, never a file',
        '<b>Location</b> chooses where downloads go, and <b>Ask where to save each file</b> brings up Windows’ Save window before a download starts instead. Cancel it and nothing is downloaded',
        '<b>Drag a finished download</b> out of the list onto the desktop or into a folder',
        '<b>A downloaded program asks before it opens</b> — installers, scripts and disk images too. Aviary never opens a download by itself',
        'A download keeps going when you close the tab it came from, and one whose connection drops carries on where it stopped when the site allows it. Closing Aviary while something is downloading asks first, and a download stopped that way is listed with a button to fetch it again',
        'A private window keeps a list of its own, never written down and gone with the window'
      ]},
      {h:'Links and tab groups', items:[
        '<b>Ctrl-click or the middle button</b> opens a link in a new tab behind the one you are on — next to it, in the order you opened them, unless new tabs are set to go at the end. <b>Ctrl+Shift-click</b> opens it in front, <b>Shift-click</b> in a new window, and <b>Alt-click</b> downloads it',
        'In the right-click menu, <b>Open Link in New Tab</b> opens it behind too, and <b>Open Link in New Window</b> joins it',
        '<b>Tab groups.</b> Keep a set of tabs under a name and switch between sets — from the <b>Tab Groups</b> pane in the sidebar, from the button with the group’s name beside the sidebar button, or with <b>Move to Tab Group</b> in a tab’s right-click menu. A group saves itself as its tabs change. Not in a private window',
        'Coming back to a group loads only the tab in front; the others wait until you choose them, so even a big group comes back quickly. Pinned tabs stay where they are through every switch',
        'A tab’s right-click menu opens from the keyboard now too — the menu key or <kbd>Shift+F10</kbd>'
      ]},
      {h:'The Experimental menu', items:[
        '<b>Settings → Experimental</b>: twenty unfinished features, each with what it does, <b>what might happen</b>, and a label — <b>Safe to try</b> or <b>Some sites may look wrong</b>. None of them can make Aviary less safe, and <b>Turn All Off</b> puts everything back at once',
        'If Aviary — or its browser engine — stops unexpectedly soon after you change one, the next launch starts with every experiment off and asks whether to turn them back on',
        'The ones that change the browser engine say so, with a <b>Restart Aviary</b> button right under the switch',
        '<b>Speed and memory</b>: turn off smooth scrolling · open pinned tabs only when you click them · mute tabs in the background',
        '<b>Looks</b>: make every website dark — tab by tab, never Aviary’s own pages · tint the toolbar to match the page · thin scrollbars on websites · remember each website’s zoom · use Reader on every article',
        '<b>Tabs</b>: a preview when you point at a tab · switch to a tab that is already open instead of opening it twice · pop a playing video out when you switch tabs · close tabs you have not looked at in a week · double-click below your tabs for a new one',
        '<b>Privacy</b>: forget everything when Aviary closes, except the sites you choose to keep · strip even more tracking from links · block scripts from other websites · stronger fingerprint protection · stop link-click pings',
        '<b>Troubleshooting</b>: show speed and memory on top of pages · turn off video hardware decoding'
      ]},
      {h:'Four settings that only promised, now real', items:[
        '<b>Hardware acceleration</b> can be switched off: the processor draws instead — a troubleshooting step for pages that flicker, go black or draw wrongly',
        '<b>Auto-Play</b> has Safari’s three choices: Allow All Auto-Play, Stop Media with Sound — what Aviary has always done — and Never Auto-Play, which keeps every video and sound still until you press play',
        '<b>Preferred language</b> asks websites for English — United States or United Kingdom — or Filipino, or follows Windows. Cebuano is not offered: the browser engine cannot ask for it',
        '<b>Minimum font size</b> keeps text on websites from being drawn smaller than 12, 14, 16 or 18 pixels — the browser engine’s own setting, the one Chrome and Edge have'
      ]},
      {h:'Bird News, part three — five picks from Brave, Safari and Chrome', items:[
        '<b>Search your open tabs</b> with <kbd>Ctrl+Shift+A</kbd> — every tab in every window of the same kind, by title or address. Private and ordinary windows are never listed together',
        '<b>Forgetful browsing.</b> Choose, from the shield, for any site to be forgotten — its cookies and everything it stores — when you close its last tab, or five minutes, an hour or a day after. Opening it again in time cancels it. Settings lists every forgetful site',
        '<b>Safety Check</b> in Settings reads back what could be safer — Shields lowered for sites, HTTPS, cookies, the age of the filter lists — with a button to fix each one',
        '<b>Start Page backgrounds</b>: five drawn by Aviary out of the look you are using, so each follows Classic, Prism 2, light and dark, and a sixth that is your own picture',
        '<b>Picture in picture</b> from the right-click menu of any video whose site allows it'
      ]},
      {h:'Bird News', items:[
        '<b>Live news on your Start Page</b>, right under Favourites: <b>The World</b> from BBC News, Al Jazeera and The Guardian, and <b>The Philippines</b> from Inquirer, Rappler and GMA News, side by side. Each publisher gets a turn, newest first',
        '<b>Every headline exactly as its site wrote it</b>, with who wrote it and when. Aviary never rewrites, summarises or ranks anything — press a story and you are on the publisher’s own page',
        '<b>It keeps itself up to date</b> — every 15 minutes by default, or every 30, every hour, or only when you open the Start Page. A site with nothing new answers in a few bytes',
        '<b>All the stories in Bird News</b> opens the full list; Settings → <b>Bird News</b> has a switch for every publisher, room for any other news feed you like, and a <b>Right now</b> line saying what each site answered last time',
        'Aviary asks each site as itself, sends no cookies, and never fetches from a private window. <b>Switch Bird News off and nothing is fetched at all</b>',
        'One of the six stamps its stories with the wrong time zone; Aviary corrects it from that site’s own clock and says so, rather than showing its news as eight hours in the future'
      ]},
      {h:'Bird News, part one — memory saver and improvement data', items:[
        '<b>Memory saver has four modes.</b> <b>Chill</b> sleeps a tab you have left alone for an hour; <b>Balanced</b>, the default, after half an hour; <b>Aggressive</b> after five minutes, and it lets go of every background tab the moment you minimise the window. <b>Off</b> sleeps nothing. The same rules keep every mode safe: never a tab playing sound or video, never the tab you are on',
        'If memory saver was on before, it is Balanced now; if it was off, it stays off',
        '<b>Improvement data can keep 700 MB</b> — it was 650',
        '<b>My filters joined local improvement data.</b> The rules you write are recorded as you wrote them, not just counted. Recognised secrets in logged text are masked on a best-effort basis; sensitive information can remain. The Privacy Policy describes the current limits',
        '<b>Frame timing</b>, if you want it: how smoothly Aviary draws, once a minute. It is a separate switch and stays off — asking Windows for every frame keeps the graphics card redrawing, so it is the one measurement that costs what it measures',
        'A tab closing during a busy moment no longer shows up as a problem in the improvement data. Nothing was wrong; it was being reported as if something was'
      ]},
      {h:'A Iconic Fix — the icon, and what Aviary is doing', items:[
        '<b>The app icon really changes the taskbar now.</b> It always changed the window’s own icon — but Aviary had no identity of its own as far as Windows was concerned, so the taskbar button drew the icon baked into the program file and never looked at the window’s. Aviary introduces itself properly now',
        '<b>The row shows you which tile you are on</b>, drawn: choosing one is something you can see, on the page where you chose it',
        '<b>Performance reads like Task Manager.</b> Every part of Aviary on its own line with its own columns — which process, memory, processor, graphics, graphics memory and handles — <b>sortable by any of them</b>, with the tabs a page process is drawing listed underneath it and a total at the foot',
        '<b>The busiest is shaded</b>, against the busiest row rather than a fixed number, so the one doing the work is the one that catches your eye',
        '<b>Memory saver now actually saves memory.</b> It only ever asked background tabs to drop their priority — a hint the engine could ignore, which left a background tab sitting on hundreds of megabytes. Now <b>a tab you have not looked at for a while is put to sleep</b> and really does hand it back; it wakes on the page you left the moment you click it',
        'Nothing is slept that should not be: never a tab playing sound or video (the engine itself refuses), never the tab you are on, never one of Aviary’s own pages, and never anything in a private window. How soon is up to you — M4.9 turned it into four modes',
        '<b>Storage Usage draws every share</b>, so which of the eight is actually big is a glance rather than a hover'
      ]},
      {h:'Immediate Fix — the menus answer again', items:[
        '<b>Every menu works again.</b> The arrival M4.6 gave menus was applied to the part of a menu that decides where it is, not to the part that is drawn — so a menu appeared exactly where it should and then answered your clicks somewhere else entirely. Clicking anything in it counted as clicking outside: the menu simply closed and nothing happened',
        'That took the <b>app menu</b> with it — Settings, the Collection, Downloads, New Tab, Help — and the <b>Aa</b> menu, the tab menus and the sidebar’s',
        'The menus still grow out of the button that opened them; only what the growing is applied to has changed',
        '<b>Leaving full screen</b> no longer leaves a hidden bar behind: a row that was not on screen when the chrome lifted away is now put back properly instead of being skipped'
      ]},
      {h:'Aviary has an icon', items:[
        '<b>A birdcage dome</b>, the same mark that is on the Start Page and in Settings — on a blue tile, or on a Prism 2 one',
        'Accessibility → <b>App Icon</b> switches the window, the taskbar and Alt-Tab between them while Aviary runs',
        'This build is now called <b>The Long Run</b> — Alpha Build 5 has run further than any build before it'
      ]},
      {h:'The Collection', items:[
        '<b>The Collection</b> — 49 of Grant’s projects inside Aviary, running with no internet: every Wally2TTD from v1.8 to 2.4.2, the Silver prequel, Jurassic Empire, EMBER, The Lost and the rest',
        '<b>Wally2TTD 2.4.2 and Jurassic Empire</b>, both built in Godot, now play right in a tab',
        'New landing pages for Wally2TTD 2.4.1 &amp; 2.4.2, the Wally2TTD Launcher, WallyCore1 and TinyCalc — the things a browser can’t run itself',
        'Open it from the app menu, or from its row on the Start Page',
        'Every exhibit is a copy; the originals in Documents are never touched',
        '<b>Five more exhibits</b> (14 Sep): the PARALLAX site, a Dev Log, Console Spectrum, FileMaker Beta and a battery that charges itself',
        'The Collection wears <b>Prism 2</b> now, and every exhibit has <b>a page of its own</b> — its story, its placard, its neighbours by date — with Play one press away'
      ]},
      {h:'Privacy', items:[
        '<b>Third-party cookies are really blocked</b> — the way ads follow you from one site to the next',
        '<b>Global Privacy Control</b> asks every site not to sell or share your data, replacing Do Not Track',
        '<b>Tracking is taken off links</b> — fbclid, gclid, utm_ tags and more — before the next site sees it',
        '<b>HTTPS first</b>, with a clear way through when a site has no secure version',
        'Sites learn which site you came from, never the page you were reading',
        'Your address on your home network is hidden from video-calling features',
        'The Safari identity now holds up: the extra Chromium details page scripts could read are gone',
        'The Privacy Report counts the last seven days or all time, with bandwidth and time saved'
      ]},
      {h:'Browsing', items:[
        'A <b>private window</b> that forgets everything when you close it — <kbd>Ctrl+Shift+N</kbd>',
        'Saved passwords, and suggestions for forms as their own switch, off until you want them',
        '<b>Website data</b>: see what each site has stored, and remove any one of them',
        'Full screen with <kbd>F11</kbd>, and videos that fill the whole screen'
      ]},
      {h:'Aviary', items:[
        '<b>Prism 2</b> wears the interface study’s capsule now: a sheen from the top, a rim that catches the light at two corners, soft shadows in three layers, and buttons that dip when you press them',
        '<b>Updates</b> — this page: the build you are on, what every build brought, and what is coming',
        'Builds have names: Alpha Build 1 to 5, then Beta Build 1 and 2',
        '<kbd>Ctrl+,</kbd> opens Settings, the way it does in Safari',
        'Only one Aviary runs at a time — opening it again brings the one already open to the front',
        '“Allow data collection for improvements” keeps detailed records on this computer to help find problems. This feature has no upload or email sender. Secret masking is best effort, so treat the folder as sensitive and read the Privacy Policy before sharing it',
        'That folder can now keep up to 650 MB — it was 200 MB, then 500 MB — so it holds a longer history to learn from'
      ]},
      {h:'Safety fixes', items:[
        'A website could change Aviary’s settings — closed',
        'A page could pretend to press Aviary’s keyboard shortcuts — closed',
        'A website could be told when you changed some settings, such as the zoom level — closed',
        'Blocking now reaches trackers inside frames from other sites'
      ]},
      {h:'Fixes', items:[
        'Full screen went from window to page in one jump, with a freeze in the middle. It moves now, and the freeze is spent where nothing is on screen',
        'Settings and the store disagreed about “Keep the lists up to date” — the page read a switch saved before M4.5 as Off while the store still held the old value. The value itself is brought forward now',
        'Aviary seemed to freeze for up to a second while you were doing nothing. It was Windows’ own move-and-resize hold — dragging or holding the window’s edge stops every app the same way. Aviary now knows the difference and says which it was',
        'With tabs set to the top bar, the sidebar still listed them, and at start-up it could say “0 Tabs” beside an open page',
        'The ad blocker’s slowest check was 3.5–7.4 ms on long video addresses, felt as a stutter. Now under 1 ms',
        'Reset settings, Clear browsing data and Clear site icons did their work but left the Settings page showing the old values',
        'Tabs could lose their titles and icons while the sidebar was open',
        'A tab opened by a screen reader had no name until you clicked it',
        'In the dark theme, websites with no colours of their own came out as black text on dark grey. They now sit on white, as they do in Safari and Chrome, and a new tab shows nothing until its page has drawn',
        'A private window went on searching with the old engine after you changed it in Settings',
        'Visiting an ad or tracking company’s own website showed a blank page instead of the site',
        'Two site icons arriving at the same moment could leave the older one saved',
        'Pinning Aviary to light or dark left parts of it, and its menus, in the other theme’s colours',
        'Pinning a tab failed every time',
        'The Privacy Report’s chart never grew, and the report started again every launch',
        'A site’s own “page not found” page was hidden behind Aviary’s error panel',
        'Every download was followed by a false “page didn’t load” panel',
        'Google’s site icon never loaded',
        'A padlock showed beside a secure connection that had failed',
        'Minimising Aviary in the first moments after it opened could close it',
        'Shutting down or restarting Windows with Aviary open lost your last changes and was counted as a crash',
        'A message such as “can’t reach this page” belonged to the window rather than its tab, so it could appear over the wrong page — each tab now keeps its own',
        'A page that crashes now says so, with a Reload Page button',
        'A setting changed at the very moment Aviary was reading its settings back could fail to save',
        'The improvement data’s summary showed file sizes from the session before',
        'A second copy of Aviary from another folder now says Aviary is already open, instead of sharing its data',
        'A download from a link that opens a new tab brought Edge’s own Downloads panel up over Aviary',
        'Safety Check said Aviary warned before opening a downloaded program, when nothing did. Now it does',
        'A website’s own instructions to load pages early could load them around Aviary — past Shields and Global Privacy Control',
        'Settings → Performance kept measuring after you had left it',
        'A page in Reader offered “Show Reader” once another tab had loaded, and choosing it did nothing',
        'Memory saver could put a tab to sleep straight after you had been reading it',
        '“Underline links” reached Aviary’s own pages while improvement data was on',
        'Exit in the app menu closed a window of many tabs without asking, and closing the last tab stopped a running download without asking'
      ]}
    ]},
  /* Beta Prep 1 is a literal update that REPLACES Alpha Build 5 as the build you are on (Grant, 25 Oct 2026). It
     keeps phase 5 underneath, so no settings row changes meaning; BuildInfo.PrepNumber picks this entry and
     Alpha Build 5 moves down to Earlier builds, unchanged. Dates were checked against the git history (author
     times, +08:00) on 25 Oct 2026: Alpha Build 5 was stamped on Wednesday 21 October at 07:03 (CI run created
     20 Oct 23:02 UTC); the work in this prep landed 21 to 24 October and this build was made on 25 October. */
  { phase:5, prep:1, name:'Prism 2, privacy and a newer Windows base', when:'25 Oct 2026',
    summary:'The first update after Alpha Build 5: everything done from 21 to 24 October, gathered into one. More preps will follow on the way to Beta Build 1.',
    short:'Prism 2, a Privacy Policy, YouTube and shortcut fixes, a newer Windows base and fresh ad-blocker lists — everything since Alpha Build 5.',
    /* Press the card at the top to open this list, as with Alpha Build 5. A prep's items are "changes", not milestones:
       each says what was asked for or found, what was done and what got fixed, in plain words. All are done once it is
       installed (renderUpdates), and `when` is the day the work landed (git author times, +08:00). */
    unit:'changes',
    milestones:[
      {n:'1', t:'Privacy and security, before any accounts', when:'21 Oct',
       d:'Grant asked for stronger privacy and blocking, and a Privacy Policy, before any account exists. Aviary now has the Privacy Policy in Settings, blocks the link-tracking pings sites use, and stops at an invalid certificate with no way past it. It refuses permission requests from plain-HTTP sites, and forgets what was changed in a private window when the last one closes. Fixed along the way: passwords, tokens and codes could end up in crash logs and improvement data. They are masked far more widely now, though masking is best effort.'},
      {n:'2', t:'YouTube plays again', when:'22 Oct',
       d:'Found in the review of Aviary that Grant asked for. With Identify as Safari switched on, YouTube’s player stopped after about forty seconds with “Something went wrong”. Fixed: Aviary now always shows YouTube the engine’s own identity, and every other site still gets what the switch says.'},
      {n:'3', t:'Everyday shortcuts and new tabs', when:'22 Oct',
       d:'Also from the review: keys people reach for were missing. F5 and Ctrl+F5 reload, Alt+← and Alt+→ go back and forward, F3, Shift+F3, Ctrl+G and Ctrl+Shift+G step through Find matches, Ctrl+P prints, Ctrl+N opens a new window, and Ctrl+Shift+T reopens the tab you just closed. A new tab now puts the cursor in the address bar, and Escape puts back the address you had.'},
      {n:'4', t:'Prism 2, the look', when:'23 Oct',
       d:'Grant asked for the problems found in the Prism review to be fixed. Fixed: small grey text and the main button fell short of the AA contrast level (now every character passes, light and dark); the glass rim blurred itself instead of the page behind it; the landing page promised more glass than the Windows app draws, and now says what the app keeps; reduced transparency, increased contrast and forced colours were not handled; and the colours lived in three places, now one file that a check keeps honest.'},
      {n:'5', t:'Groundwork for accounts', when:'23 Oct',
       d:'Built before any account exists, so it rests on checked parts: a strict content policy for Aviary’s own pages, a sealed store for secrets that only your Windows user can open, and the building blocks for signing in. None of it is on a screen yet. There is no account, sign-in or sync in Aviary.'},
      {n:'6', t:'Newer Windows parts', when:'23 Oct',
       d:'The Windows App SDK Aviary ran on, version 1.7, stopped being supported on 18 March 2026. Fixed: Aviary now uses 2.5.1, with only the four parts a browser needs, and Win2D 1.4.0. It ships fewer files too, 466 instead of 534 and 177 MB instead of 237 MB. Aviary’s own code did not have to change.'},
      {n:'7', t:'Fresh ad-blocker lists', when:'23 Oct',
       d:'The EasyList and EasyPrivacy lists that ship with Aviary were from September. They were refreshed from easylist.to on 23 October; the Cookie notices and Social widgets lists were not. Lists only stay fresh by themselves if Settings → Shields → Keep the lists up to date is set to Daily or Weekly. It is Off until you switch it on.'},
      {n:'8', t:'The PARALLAX signup really sends', when:'24 Oct',
       d:'On the PARALLAX exhibit in the Collection, Join the Quantum Division did not actually send anything. It now opens a new page that posts through FormSubmit to the Bird News inbox, and tells the visitor honestly whether it was delivered.'}
    ],
    notes:[
      {h:'About this update — 25 October 2026', items:[
        '<b>Beta Prep 1 replaces Alpha Build 5 as the build you are on</b>, version 0.5.1. Alpha Build 5 (0.5.0, all sixteen milestones, finished on 21 October) stays below under Earlier builds, unchanged',
        'It gathers everything done since then, from 21 to 24 October. More preps will follow on the way to Beta Build 1. Aviary is still unsigned'
      ]},
      {h:'Prism 2, the look — 23 October 2026', items:[
        '<b>One file of design numbers.</b> The Prism 2 look, the landing page and the design mock-up now take their colours and glass from it, and a check fails if any copy drifts',
        '<b>Easier to read.</b> Small grey text, the main button and the status tags were raised to the AA contrast level and measured on the real pages: every character passes, light and dark. In the Windows app the address-box hint went from 4.23 to 4.85 contrast in the light look',
        '<b>A better rim.</b> The glass rim is now its own layer beside the glass, so it works on the page behind it instead of on itself',
        '<b>Accessibility modes.</b> Pages follow reduced transparency, increased contrast and forced colours. The landing page says plainly which parts of the glass the Windows app keeps and which it does not, and no longer asks Google Fonts for anything'
      ]},
      {h:'Privacy and security — 21 to 23 October 2026', items:[
        '<b>A Privacy Policy inside Settings</b>, offline and written from the same text as the shipped PRIVACY.md. It says what this build keeps, what optional diagnostics record, which Microsoft services are involved, and what would need separate consent before any future reporting',
        '<b>Tighter privacy and Shields.</b> Link tracking pings, the quiet notice a link sends when you click it, are blocked while Shields is up, including a site’s own. A site with an invalid certificate shows its error with no Continue to site button. Permission requests from plain-HTTP sites (other than your own computer) are refused, and a private window never saves a permission answer. Shields changes and HTTP exceptions made in a private window are forgotten when the last private window closes. A script on a page can no longer open another program by itself; links you click still go through Windows’ own checks',
        '<b>Limits on what Aviary fetches for itself.</b> Filter-list updates come only from approved HTTPS addresses, with no cookies and no redirects, a size limit and a time limit, and a rejected update keeps the old list. Site icons follow Shields’ rules, are capped at 256 KB and eight seconds, and Bird News now gives up after fifteen seconds',
        '<b>Diagnostics masks more.</b> Passwords, tokens, one-time and recovery codes, card security codes and similar are masked in improvement data and in both crash logs, in headers and addresses as well as in text, and diagnostics never watches a private tab. Masking is best effort and can miss things, so treat that folder as sensitive',
        '<b>Groundwork for accounts, not connected to anything.</b> Aviary’s own Start Page and Settings now carry a strict content policy: only their own script runs and nothing reaches the network. Built and tested but on no screen yet: a sealed store for secrets tied to your Windows user, and the building blocks for signing in. No account, sign-in or sync exists in Aviary'
      ]},
      {h:'Everyday use — 22 October 2026', items:[
        '<b>YouTube plays again.</b> With Identify as Safari switched on, YouTube’s player stopped after about forty seconds with “Something went wrong”. Aviary now always shows YouTube the engine’s own identity; other sites still get what the switch says',
        '<b>Everyday shortcuts.</b> <kbd>F5</kbd> and <kbd>Ctrl+F5</kbd> reload, <kbd>Alt+←</kbd> and <kbd>Alt+→</kbd> go back and forward, <kbd>F3</kbd>, <kbd>Shift+F3</kbd>, <kbd>Ctrl+G</kbd> and <kbd>Ctrl+Shift+G</kbd> step through Find matches, <kbd>Ctrl+P</kbd> prints and <kbd>Ctrl+N</kbd> opens a new window. <kbd>Ctrl+Shift+T</kbd> reopens the tab you just closed, remembered in memory only and never for private windows or forgetful sites. A page that wants a key for itself, such as an editor’s Ctrl+P, hears it first',
        '<b>New tabs and the address bar.</b> A new tab puts the cursor in the address bar, Escape puts back the address you had, and the address bar no longer spell-checks or predicts text'
      ]},
      {h:'Under the hood — 23 October 2026', items:[
        '<b>Newer Windows parts.</b> Aviary moved to Windows App SDK 2.5.1, because version 1.7 stopped being supported on 18 March 2026, and to Win2D 1.4.0. It carries only the four parts of the SDK a browser needs, so the SDK files it ships went from 534 files and 237 MB to 466 files and 177 MB',
        '<b>Newer ad-blocker lists.</b> The EasyList and EasyPrivacy lists that ship with Aviary were refreshed from easylist.to on 23 October. The Cookie notices and Social widgets lists were not'
      ]},
      {h:'The Collection — 24 October 2026', items:[
        '<b>The PARALLAX exhibit’s signup really sends.</b> Join the Quantum Division now opens a new page in the Collection that posts through FormSubmit to the Bird News inbox, and tells the visitor honestly whether it was delivered'
      ]},
      {h:'Not in this update', items:[
        'Accounts, Google sign-in, cloud sync, an installer, automatic updates and macOS'
      ]}
    ]},
  /* Beta Prep 2 — 21 November 2026 (Grant asked for all of it that day; the legal words were read and
     approved by him before they shipped). Same shape as Beta Prep 1: a pressable card of dated changes,
     each saying what was asked for or found, what was done and what got fixed. */
  { phase:5, prep:2, name:'Legal pages, a search bar and stronger protection', when:'21 Nov 2026',
    summary:'The second update on the way to Beta Build 1: Aviary’s legal pages, a search bar in the middle of the Start Page, and privacy, safety and speed work right across Settings.',
    short:'Terms of Use and a Copyright notice, a search bar in the middle of the Start Page, a rebuilt Safety Check, two new protections, a much bigger Bird News and Quik’s own numbers.',
    unit:'changes',
    milestones:[
      {n:'1', t:'Terms of Use and a Copyright notice', when:'21 Nov',
       d:'Grant asked for Aviary’s legal pages, and to read and approve every word first. Aviary now has Terms of Use and a Copyright notice, in plain words, in Settings → Legal. The first time it opens, and again if the Terms ever change, Aviary shows them and waits for “I agree” before it makes a single tab. Agreeing saves three things on this computer — that you agreed, which revision, and the date — and sends nothing.'},
      {n:'2', t:'A Privacy Policy that keeps up', when:'21 Nov',
       d:'Grant asked for the policy to be updated every time Aviary starts to keep or send something new. It was rewritten for this build and now says so itself: which build it was read against, and a list of what changed and when. A check stops a build being made on a policy nobody re-read, and the Start Page tells you once when the policy changes.'},
      {n:'3', t:'A search bar in the middle of the Start Page', when:'21 Nov',
       d:'Grant asked for it after studying Brave’s new tab page. A new tab now puts the keyboard in a search bar in the middle of the page, and typing anywhere on the Start Page lands in it. It searches with your search engine and lists your own pages as you type; an address typed there is opened, never sent as a search. The address bar is still at the top for addresses, one click or Ctrl+L away, and both choices have a switch in Get started.'},
      {n:'4', t:'Safety Check, rebuilt', when:'21 Nov',
       d:'It now checks more — link pings, tracking redirects, pop-ups, what websites may ask for, SmartScreen, sites you let load without a secure connection, saved passwords and form entries — and shows a score, the findings in four groups, the part of Aviary each belongs to, and one button that fixes everything fixable. Stronger settings that cost something, like Strict Shields, are offered rather than counted against you.'},
      {n:'5', t:'Two new protections', when:'21 Nov',
       d:'Skip tracking redirects: links on Facebook, Instagram, Google, YouTube and others go through the company’s own redirect page, which notes the click; where the real address is written in the link, Aviary goes straight to it. What websites may ask for: location, camera, microphone and notifications can each be set to Block, which refuses every site without a question and takes back what sites were allowed before.'},
      {n:'6', t:'Settings in groups, and Prism 2 by name', when:'21 Nov',
       d:'Appearance, Content, Shields, Privacy and security and Bird News were each one long list; their rows now sit under plain headings. Liquid Glass is called Prism 2 everywhere — the name of Wally Design’s glass, which it has been drawn from since October — and “Safari look” is simply Look, with a small picture of each to press. A saved Liquid Glass opens as Prism 2.'},
      {n:'7', t:'Bird News, much bigger', when:'21 Nov',
       d:'The Bird News page is a page of its own now: tabs for each place and topic, a filter, a button for each publisher, the newest story given room and the rest grouped by when. Each story shows its publisher’s own short summary, can be put on the Reading List, and is drawn fainter once you have read it. Three topics — Technology, Science and Sport, from the same six publishers — are there to switch on, and are off until you do.'},
      {n:'8', t:'Quik, with your own numbers', when:'21 Nov',
       d:'Settings → Quik used to quote the development computer. It now shows this computer’s figures: how long this launch took, the last launch with Quik beside the last without, and how quickly new tabs opened. Pages Aviary itself opens in a new tab — a favourite, a search for selected words — take the ready tab too, and you choose how long recent tabs stay awake, from 15 minutes to 2 hours.'},
      {n:'9', t:'Performance and Storage, more exact', when:'21 Nov',
       d:'Measured against Windows on 21 November: Performance listed eight processes where Windows had nine, because the browser engine leaves its crash reporter out of its own list. It is counted now, so the total matches. Helpers that were all called “Network, storage and sound” are named for what each one is, and every process says what it is for. Storage Usage already matched Windows to the byte; every file Aviary writes now has a name of its own.'}
    ],
    notes:[
      {h:'About this update — 21 November 2026', items:[
        '<b>Beta Prep 2 replaces Beta Prep 1 as the build you are on</b>, version 0.5.2. Beta Prep 1 (0.5.1, 25 October) and Alpha Build 5 (0.5.0) stay below under Earlier builds, unchanged',
        'Everything in it was made and tested on 21 November 2026. More preps will follow on the way to Beta Build 1. Aviary is still unsigned'
      ]},
      {h:'Legal and privacy — 21 November 2026', items:[
        '<b>Terms of Use and a Copyright notice</b>, in Settings → Legal with the Privacy Policy, and on the “I agree” screen where all of it can be read offline before agreeing. Aviary is free, comes as it is, and all rights in it are reserved to Grant at Wally Studios',
        '<b>The “I agree” screen</b> comes up before Aviary makes its first tab — on the first launch, and again whenever the Terms change — so nothing is browsed behind it. Quit Aviary closes the app. Reset settings does not forget that you agreed',
        '<b>The Privacy Policy, revision 21 November 2026</b>, describes everything this update keeps on your computer: the record of agreeing, the answers you gave sites, news summaries and Quik’s two startup times. It names the build it was read against and lists its own changes'
      ]},
      {h:'The Start Page — 21 November 2026', items:[
        '<b>A search bar in the middle</b>, under the Aviary mark, with your search engine’s name on it. Arrow keys walk the list, Enter searches, Escape clears. Under it the page says, truthfully, whether typing there sends anything before Enter',
        '<b>Suggestions follow the address bar’s rule exactly</b>: off until you switch them on in Search engine, only to the engine you chose, never an address and never from a private window',
        '<b>Two switches in Get started</b>: Show the search bar, and whether a new tab’s typing goes to it or to the address bar'
      ]},
      {h:'Protection — 21 November 2026', items:[
        '<b>Skip tracking redirects</b>, on by default in Privacy and security, for a short list of redirect pages known to do nothing but count clicks. Services that scan a link for danger are left alone, and shorteners, whose links do not contain the destination, cannot be skipped',
        '<b>What websites may ask for</b>, in Content: Ask or Block for location, camera, microphone and notifications, and a button that forgets every answer you gave a site',
        '<b>Safety Check</b> gained a score, groups, a Fix everything button, and checks for both of the above. It can also forget the sites you allowed to load without a secure connection'
      ]},
      {h:'Settings — 21 November 2026', items:[
        '<b>Rows in groups</b> on Appearance, Content, Shields, Privacy and security and Bird News, with shorter, plainer words',
        '<b>Prism 2</b> is the name of the floating glass look, in Settings, in these notes and on the landing page. Appearance → Look shows a picture of each look',
        '<b>Legal</b> is a new page in Settings, and About Aviary links to all three documents'
      ]},
      {h:'Bird News and Quik — 21 November 2026', items:[
        '<b>The Bird News page</b>: tabs, a filter, publisher buttons, summaries, a Reading List mark on every story, and Check now. Headlines and summaries are still exactly the publisher’s own words, and no pictures are fetched',
        '<b>Topics</b>: Technology, Science and Sport, each one switch that names every publisher it asks, each off until switched on',
        '<b>Quik</b>: this computer’s own launch and new-tab times, ready tabs for pages Aviary opens, and a choice of how long recent tabs stay awake'
      ]},
      {h:'Measuring — 21 November 2026', items:[
        '<b>Performance</b> counts every process Aviary runs, including the engine’s crash reporter, and names each helper: Network service, Storage service, Sound service',
        '<b>Storage Usage</b> names every file Aviary writes in your profile'
      ]},
      {h:'Not in this update', items:[
        'Accounts, Google sign-in, cloud sync, an installer, automatic updates and macOS. No email address is published for Aviary yet'
      ]}
    ]},
  /* Beta Prep 3 — 23 December 2026 (Grant: "do a proper integration to aviary"). Same shape as the two before it. */
  { phase:5, prep:3, name:'Wally Secure Enclave, built in', when:'23 Dec 2026',
    summary:'The third update on the way to Beta Build 1: Wally Secure Enclave, Grant’s own protector, is part of Aviary.',
    short:'Harmful sites, look-alike names, pages that reach into your home, downloads in disguise and commands hidden on your clipboard are stopped, with the reason.',
    unit:'changes',
    milestones:[
      {n:'1', t:'Wally Secure Enclave, built in', when:'23 Dec',
       d:'Grant’s own protector is part of Aviary now, with a page of its own in Settings. Shields is for ads and trackers; this is for sites and requests that are trying to do harm. It is on from the start, each part has its own switch, and Safety Check looks at it too. Everything is checked on this computer, and nothing about what you open is sent anywhere. It cannot catch everything, and it never says a site is good: only what it stopped, and why.'},
      {n:'2', t:'Harmful sites are stopped before they open', when:'23 Dec',
       d:'Each address is checked before its page starts, and again at every step of a redirect. A site on a list of harmful sites, or with a name made to look like a well-known one, shows a panel in its place that names the site, the reason and who found it, with Go Back and Open Anyway. Opening one anyway lasts until you leave it; the shield in the toolbar can let a site through for good, and Settings lists those and takes them back.'},
      {n:'3', t:'Pages cannot quietly reach into your home', when:'23 Dec',
       d:'A page on the internet can ask your browser to talk to your router, your other devices, or a program on this computer, without you seeing it. Those requests are refused now, and so are parts loaded from harmful sites, while the page itself stays open. The shield counts them and says which. Typing your router’s address yourself still works, and so does signing in to an app on this computer.'},
      {n:'4', t:'Downloads in disguise, and risky links', when:'23 Dec',
       d:'Aviary asks before saving a program dressed as a document, a program sent without encryption, or anything from a listed site; the careful answer is the default, and nothing is saved without yours. A few kinds of link start a Windows tool instead of an app and are used on the web only to attack: those are refused even when clicked. Microsoft Defender SmartScreen still checks downloads as before.'},
      {n:'5', t:'Commands hidden on your clipboard', when:'23 Dec',
       d:'Some fake “I am not a robot” pages put a command on your clipboard and ask you to paste it into Windows. No website rule stops that, because the person does the pasting. When a page in Aviary copies such a command, Aviary takes it off again, says what it was, and offers to put it back. Only text copied by a page is looked at, never what you copy in other programs, and it is not saved.'},
      {n:'6', t:'A list of harmful sites comes with Aviary', when:'23 Dec',
       d:'Aviary carries a list of more than 390,000 sites reported for phishing, from the free Phishing.Database project, as it was on 23 December 2026. Nothing has to be downloaded or set up. A second list, of popular sites, keeps one bad page from blocking a whole well-known site. A newer Aviary brings newer lists.'},
      {n:'7', t:'A stopped page is not contacted at all', when:'23 Dec',
       d:'Found while testing this: when Aviary cancelled a page, the browser engine still sent that page’s one request a moment later, so the site learned that somebody came. It happened with the new checks, and with the warning Strict Shields has shown since Alpha as well. Both now answer that request inside Aviary, and a test server that writes down every visitor saw none.'}
    ],
    notes:[
      {h:'About this update — 23 December 2026', items:[
        '<b>Beta Prep 3 replaces Beta Prep 2 as the build you are on</b>, version 0.5.3. Beta Prep 2 (0.5.2, 21 November), Beta Prep 1 (0.5.1) and Alpha Build 5 (0.5.0) stay below under Earlier builds, unchanged',
        'Everything in it was made and tested on 23 December 2026. More preps will follow on the way to Beta Build 1. Aviary is still unsigned'
      ]},
      {h:'What it checks — 23 December 2026', items:[
        '<b>Addresses</b>, before a page opens and at each redirect: the list of harmful sites that comes with Aviary, and its own check for names made to look like a known one. A very popular site that appears on a list as a whole is not stopped; one harmful page on it still is',
        '<b>Background requests</b>: harmful sites, your home network, this computer, and scripts sent without encryption to an encrypted page',
        '<b>Downloads, links and copied commands</b>: only the clear cases. An ordinary program keeps the usual “opening downloaded programs” question'
      ]},
      {h:'Your choice comes first — 23 December 2026', items:[
        '<b>Open Anyway</b> is for this tab, until you leave the site. <b>Let this site through</b>, in the shield’s popover, is for good, and Settings → Wally Secure Enclave takes it back',
        'A page on a shared address, such as one on github.io, is let through on its own, never with the others there. A choice made in a private window is forgotten with the last private window'
      ]},
      {h:'What it cannot do — 23 December 2026', items:[
        '<b>The list is as old as this version of Aviary</b>, and most harmful sites are too new for any list. Settings shows its date. Aviary does not download newer ones by itself yet',
        '<b>Only Aviary is covered</b>, not other browsers and programs. The browser engine does not tell Aviary which network a site is in, or whether its name secretly leads into your home'
      ]},
      {h:'Privacy — 23 December 2026', items:[
        '<b>The Privacy Policy, revision 23 December 2026</b>, describes what is checked, and where the sites you let through are kept'
      ]},
      {h:'Under the hood — 23 December 2026', items:[
        '<b>Light</b>: the lists are read in the background after start-up, and an address is checked in well under a thousandth of a second'
      ]},
      {h:'Not in this update', items:[
        'Accounts, Google sign-in, cloud sync, an installer, automatic updates and macOS. No email address is published for Aviary yet'
      ]}
    ]},
  { phase:6, name:'Testing 1',
    summary:'Alpha Build 5 again, made properly: everything alpha built, finished and installable — the first build meant to be lived in rather than looked at.',
    bits:['All of alpha, finished','More polish','The features alpha left out','Session restore','Crash reporting','An installer, and updates','Daily-driver testing']},
  { phase:7, name:'Testing 2',
    summary:'The second round of living in it. What goes in is decided by using Beta Build 1 for a while, not by guessing now — smoother, quicker, quieter.',
    bits:['Planned when we get there','New features and ideas','Smoothed','Optimised']}
];
var CURRENT = UPDATES.filter(function(u){ return u.phase === (BUILD.phaseNumber | 0) && (u.prep | 0) === (BUILD.prepNumber | 0); })[0];
var PROLOGUE = 'Before Alpha Build 1 there was the interface study, on 4 September 2026: both Safari looks ' +
  'against both tab layouts, in light and dark, drawn in a Windows 11 frame before any of Aviary was written.';

/* The Experimental menu (Alpha Build 5, M6) is one more entry in this array.

   A row that is not ready yet carries `phase:N` — the number of the build it arrives in.
   The badge text and the disabled state are BOTH derived from comparing that number
   against the injected build, so nobody writes a build name by hand and no badge can
   outlive the build it names: "Later in AB5" while Alpha Build 5 is a pre-release, "Beta
   Build 1" beyond it. Something deliberately never coming carries `never:'…'`. */
/* M4.8 (bug 77): the App Icon row draws both tiles and rings the one you are on.
   The setting always worked - the window's icon really did change - but the only places it
   shows are the taskbar button and Alt-Tab, so choosing one looked like it did nothing. The
   same dome as the real .ico files (tools/icon/build-icon.ps1), drawn rather than embedded so
   it costs no bytes and follows the accent. */
function icoTile(kind){
  var glass = kind === 'glass';
  var tile = glass ? 'url(#icoGlass' + kind + ')' : 'url(#icoBlue' + kind + ')';
  var ink = glass ? '#0a70e0' : '#ffffff';
  return '<span class="icotile" data-tile="' + (glass ? 'Glass tile' : 'Blue tile') + '">' +
    '<svg viewBox="0 0 48 48" aria-hidden="true">' +
      '<defs>' +
        '<linearGradient id="icoBlue' + kind + '" x1="0" y1="0" x2="0" y2="1">' +
          '<stop offset="0" stop-color="#4c9bff"/><stop offset="1" stop-color="#0a5fd6"/></linearGradient>' +
        '<linearGradient id="icoGlass' + kind + '" x1="0" y1="0" x2="0" y2="1">' +
          '<stop offset="0" stop-color="#fdfdfe"/><stop offset="1" stop-color="#dfe7f1"/></linearGradient>' +
      '</defs>' +
      '<rect x="2" y="2" width="44" height="44" rx="12" fill="' + tile + '"/>' +
      '<g stroke="' + ink + '" fill="none" stroke-linecap="round">' +
        '<path d="M12 36V23.4A12 12 0 0 1 36 23.4V36" stroke-width="2.6"/>' +
        '<path d="M24 12.6V36M18 14.4V36M30 14.4V36" stroke-width="1.5"/>' +
        '<path d="M11 36h26" stroke-width="2.6"/>' +
      '</g>' +
    '</svg><i>' + (glass ? 'Glass tile' : 'Blue tile') + '</i></span>';
}
var ICON_TILES = '<span class="icotiles">' + icoTile('blue') + icoTile('glass') + '</span>';
/* Beta Prep 2: the two looks as small drawn pictures under Appearance → Look. Pressing one picks
   it - through the row's own menu, so there is still exactly one place the setting is sent from. */
function lookTile(kind, name){
  return '<button class="looktile looktile--' + kind + '" data-look="' + name + '" aria-pressed="false" title="' + name + '">' +
    '<i class="lt__bar"></i><i class="lt__tabs"></i><i class="lt__page"></i><em>' + name + '</em></button>';
}
var LOOK_TILES = '<span class="looktiles">' + lookTile('classic', 'Classic') + lookTile('prism', 'Prism 2') + '</span>';

var SECTIONS = [
  { id:'start', icon:'start', name:'Get started', title:'Get started',
    lede:'Aviary is a privacy-first, safety-first browser for Windows 11, built one release at a time. You are on <span style="white-space:nowrap">__AV_CHANNEL__</span>.',
    rows:[
      {t:'On startup', d:'What Aviary opens with when you launch it.', phase:6, ctl:{type:'select', key:'startup', opts:['Start Page','Continue where you left off','A specific page'], value:'Start Page'}},
      {t:'Home button', d:'Show the home button in the toolbar.', ctl:{type:'toggle', key:'homeButton', value:true}},
      {t:'Start Page background', d:'What is behind the Start Page. Five of the six are drawn by Aviary out of the look you are using, so each one follows Classic, Prism 2, light and dark with nothing to download. Your own picture is copied into Aviary’s own folder, so it keeps working if you move or delete the original.', ctl:{type:'select', key:'startBackground', opts:['Glasshouse','Plain','Dawn','Dusk','Moss','Your picture'], value:'Glasshouse'}},
      {t:'Start Page sections', d:'The same switches as the Customise button in the corner of the Start Page.', ctl:{type:'none'}},
      /* Beta Prep 2 (MainWindow.StartSearch.cs): the search bar in the middle of the page, and where a new tab’s typing goes. */
      {t:'Show the search bar', d:'A search bar in the middle of the Start Page, so you can search without going up to the address bar. Type anywhere on the Start Page and it lands in the bar. It searches with your search engine, and nothing you type in it is sent anywhere until you press Enter, unless you switched on search suggestions.', ctl:{type:'toggle', key:'startSearch', value:true}},
      {t:'Typing on a new tab goes to', d:'Where the keyboard is when a new tab opens. <b>The Start Page search bar</b> is for searching; the address bar is one click, or Ctrl+L, away for web addresses and links. <b>The address bar</b> is how Aviary worked before, and what happens anyway while the search bar is hidden.', ctl:{type:'select', key:'newTabTyping', opts:['The Start Page search bar','The address bar'], value:'The Start Page search bar'}},
      {t:'Show Favourites', d:'', ctl:{type:'toggle', key:'startFavourites', value:true}},
      {t:'Show The Collection', d:'A row of Grant’s own projects, which Aviary carries and runs offline. All of them are always in the app menu.', ctl:{type:'toggle', key:'startMenagerie', value:true}},
      {t:'Show Frequently Visited', d:'', ctl:{type:'toggle', key:'startFrequent', value:true}},
      {t:'Show Reading List', d:'', ctl:{type:'toggle', key:'startReading', value:true}},
      {t:'Show Privacy Report', d:'', ctl:{type:'toggle', key:'startPrivacy', value:true}},
      {t:'Bird News', d:'Live headlines from the world and the Philippines, right under Favourites. Its own page has every switch.', ctl:{type:'goto', target:'news', label:'Bird News settings'}},
      /* Was "What works today", hand-written in Alpha Build 3 and still promising Alpha Build
         4's features two builds later. Now it is the current build's own line from UPDATES. */
      {t: CURRENT ? 'What’s new in ' + entryName(CURRENT) : 'What’s new', d: CURRENT ? CURRENT.short : '', ctl:{type:'goto', target:'updates', label:'See updates'}}
    ]},

  /* M4.9 — Bird News (BirdsNews.cs). The one part of Aviary that goes online by itself, so this
     page says exactly what it fetches, from whom, how often, and what it sends. */
  /* Alpha Build 5 M7 "Super Quik" (Grant, 26 Sep) — Quik.cs. Its switch applies at the next launch;
     its options (quik:true) are locked until Aviary is running Quik. Drawn by renderQuik. */
  { id:'quik', icon:'quik', name:'Quik', title:'Quik', quik:true,
    lede:'A quicker Aviary, in Beta. Switch it on and restart Aviary, and Quik’s own settings open up.',
    rows:[
      {t:'Quik', hero:true, d:'Quik changes how Aviary starts, so it takes effect when Aviary restarts — the first time, with a loading screen.', restart:true, ctl:{type:'toggle', key:'quik', value:false}},
      {t:'Animation speed', quik:true, d:'The Appearance row’s three speeds, and one more: <b>Quik</b>, about half the length of Quick. It is only offered here, and moves that fast only while Quik is running.', ctl:{type:'select', key:'animationSpeed', opts:['Calm','Standard','Quick','Quik'], value:'Standard'}},
      /* M7 stage 2 — MainWindow.QuikTab.cs and MainWindow.MemorySaver.cs. Each says what it costs. */
      {t:'Keep a new tab ready', quik:true, d:'Quik keeps one tab made in advance — its engine started, its Start Page drawn, out of sight — so a new tab is shown, not made. The next one is made a moment later. <b>What it costs:</b> one more page kept in memory.', ctl:{type:'toggle', key:'quikReadyTab', value:true}},
      {t:'Keep recent tabs awake', quik:true, d:'Memory saver leaves any tab you used recently alone, so going back to it is instant. <b>What it costs:</b> the memory those tabs keep.', ctl:{type:'toggle', key:'quikKeepAwake', value:true}},
      /* Beta Prep 2 — how long "recently" is (MainWindow.MemorySaver.cs). It was fixed at half an hour. */
      {t:'Keep recent tabs awake for', quik:true, d:'How long after you last used a tab it counts as recent. Longer means more tabs you can go straight back to, and more memory kept. Needs <b>Keep recent tabs awake</b> above; a tab playing sound is never put to sleep whatever this says.', ctl:{type:'select', key:'quikAwakeFor', opts:['15 minutes','30 minutes','1 hour','2 hours'], value:'30 minutes'}},
      {t:'Keep two new tabs ready', quik:true, lab:true, exp:'safe',
       d:'Prepare a second Start Page so two quick new-tab opens can both use a ready tab. Requires <b>Keep a new tab ready</b> above.',
       might:'Two extra pages stay in memory instead of one, and preparing them uses a little more processor time. Switch this off to keep only one ready.',
       ctl:{type:'toggle', key:'exp.quikTwoReady', value:false}}
    ]},
  { id:'news', icon:'news', name:'Bird News', title:'Bird News',
    lede:'Live headlines on your Start Page and on a page of their own, straight from the people who publish them. Aviary asks each site for its own news feed — as Aviary, not dressed up as a person’s browser — sends no cookies, and shows every headline and summary exactly as its site wrote it. Nothing about what you read is sent anywhere.',
    rows:[
      {t:'Bird News', group:'Bird News', d:'Show the latest stories on the Start Page. <b>While this is off Aviary fetches nothing at all</b> — nobody is reading it. The same switch as <b>Bird News</b> in the Start Page’s Customise button.', ctl:{type:'toggle', key:'startNews', value:true}},
      {t:'Check for new stories', d:'How often Aviary asks the news sites for anything new, while it is open. A site that has nothing new answers in a few bytes, so checking often costs almost nothing. <b>Only when I open the Start Page</b> never checks in the background.', ctl:{type:'select', key:'newsRefresh', opts:['Every 15 minutes','Every 30 minutes','Every hour','Only when I open the Start Page'], value:'Every 15 minutes'}},
      {t:'Right now', d:'<span id="newsstatus">Not checked yet.</span>', ctl:{type:'buttons', items:[{cmd:'newsCheck', label:'Check now'}]}},

      {t:'BBC News', group:'The World', d:'World news from the BBC, London.', ctl:{type:'toggle', key:'newsBbc', value:true}},
      {t:'Al Jazeera', d:'Al Jazeera English, Doha.', ctl:{type:'toggle', key:'newsAljazeera', value:true}},
      {t:'The Guardian', d:'The Guardian’s world desk, London.', ctl:{type:'toggle', key:'newsGuardian', value:true}},

      {t:'Inquirer', group:'The Philippines', d:'The Philippine Daily Inquirer’s news desk.', ctl:{type:'toggle', key:'newsInquirer', value:true}},
      {t:'Rappler', d:'Rappler, Manila.', ctl:{type:'toggle', key:'newsRappler', value:true}},
      {t:'GMA News', d:'GMA News Online.', ctl:{type:'toggle', key:'newsGma', value:true}},

      /* Beta Prep 2 — three topics, each ONE switch, each off until switched on, each naming every
         publisher it asks (BirdsNews.Shipped). The same six publishers; more of their addresses. */
      {t:'Technology', group:'Topics', d:'The technology desks of BBC News, The Guardian, the Inquirer, Rappler and GMA News (GMA’s is science and technology together). Off until you switch it on: it asks five more addresses, all at publishers Bird News already reads.', ctl:{type:'toggle', key:'newsTech', value:false}},
      {t:'Science', d:'The science desks of BBC News and The Guardian. Off until you switch it on: two more addresses.', ctl:{type:'toggle', key:'newsScience', value:false}},
      {t:'Sport', d:'The sport desks of BBC News, The Guardian, the Inquirer, Rappler and GMA News. Off until you switch it on: five more addresses.', ctl:{type:'toggle', key:'newsSport', value:false}},

      {t:'Your own feeds', group:'Your own feeds', d:'Any other news site’s RSS or Atom feed, one address per line — they appear under <b>Your feeds</b>. A line starting with <code>!</code> is a note. Aviary says below which lines it cannot use.', ctl:{type:'text', key:'newsCustom', value:''}},

      {t:'Show each story’s summary', group:'On the page', d:'On the Bird News page, the publisher’s own short description sits under its headline — their words, cut to a few lines, never Aviary’s. Off shows headlines alone.', ctl:{type:'toggle', key:'newsSummaries', value:true}},
      {t:'Draw stories you have read more quietly', d:'A story whose page is already in your history is drawn fainter, so what is new stands out. It is worked out on this computer from your own history, and a private window never shows it.', ctl:{type:'toggle', key:'newsDimRead', value:true}},
      {t:'The Bird News page', d:'Every story, with tabs for each place and topic, a filter, a button for each publisher, and a mark that puts a story on your Reading List. Open it from <b>All the stories in Bird News</b> on the Start Page, or the app menu.', ctl:{type:'none'}}
    ] },

  /* Beta Prep 2 (Grant, 21 Nov 2026): Appearance, Content, Shields and Privacy and security were each
     one long list. Rows now sit in named groups - a row's group:'…' starts one and the rows after
     it stay in it (groupedRows) - and the words lean on what a thing DOES rather than on which
     other browser does it. "Safari look" is "Look"; "Liquid Glass" is "Prism 2" (Looks.cs). */
  { id:'look', icon:'look', name:'Appearance', title:'Appearance',
    lede:'How Aviary looks and moves. A change here shows at once, and Aviary opens next time the way you left it.',
    rows:[
      {t:'Theme', group:'Look', d:'Follow Windows, or keep Aviary light or dark whatever Windows does.', ctl:{type:'select', key:'theme', opts:['System','Light','Dark'], value:'System'}},
      {t:'Look', d:'Aviary has two looks, and each comes in light and dark. <b>Classic</b> is solid and calm: one toolbar across the top, with the tabs under it. <b>Prism 2</b> is Wally Design’s glass: the bars float as translucent capsules, see-through enough to let Windows’ Mica show. Press a picture or use the menu.' + LOOK_TILES, ctl:{type:'select', key:'look', opts:['Classic','Prism 2'], value:'Classic'}},
      /* M4.6 — MainWindow.ApplyLookGeometry. Windows draws the three buttons itself and decides
         where they sit; the bar is what moves. Classic is already aligned, so this does nothing there. */
      {t:'Window buttons', d:'For Prism 2: where its floating bar sits, and what that does about Windows’ three buttons. <b>Floating</b> leaves the bar 8&nbsp;px down, so the buttons ride a little above its middle. <b>Buttons on the glass</b> runs the bar up into the corner so they sit on it — they are still Windows’ own buttons, so Snap Layouts keep working. <b>Bar aligned</b> keeps the side gaps and drops the top one. Classic is already lined up, and ignores this.', ctl:{type:'select', key:'windowButtons', opts:['Floating','Buttons on the glass','Bar aligned'], value:'Floating'}},

      /* Alpha Build 5 M4.5 — Motion.cs. Grant’s names: Smooth Flight is Classic’s way of moving,
         Fluid is Prism 2’s. Reduce motion (Accessibility) turns both off. */
      {t:'Animation style', group:'Motion', d:'How Aviary moves. <b>Smooth Flight</b> is crisp and quick. <b>Fluid</b> is springy and gel-like: tabs stretch toward where they are going and buttons squish when pressed. <b>Match the look</b> gives Classic Smooth Flight and Prism 2 Fluid. Accessibility → Reduce motion turns all of it off.', ctl:{type:'select', key:'animationStyle', opts:['Match the look','Smooth Flight','Fluid'], value:'Match the look'}},
      /* Alpha Build 5 M4.6 — one multiplier on every duration, in the window and in these pages. */
      {t:'Animation speed', d:'How fast all of that moves. <b>Calm</b> stretches every animation by half, <b>Quick</b> cuts it by a third. Springs keep their bounce either way — a spring’s feel is its give, not its length.<span class="qnote" id="quikspeed" hidden></span>', ctl:{type:'select', key:'animationSpeed', opts:['Calm','Standard','Quick'], value:'Standard'}},

      {t:'Tab layout', group:'Tabs', d:'A tab bar across the top, or a vertical sidebar down the side.', phase:4, ctl:{type:'select', key:'tabLayout', opts:['Top bar','Sidebar'], value:'Top bar'}},
      /* Alpha Build 5 M4.6 — four small tab choices, all live. */
      {t:'New tab position', d:'<b>After the current tab</b> keeps a tab you open from a page beside that page. <b>At the end</b> puts every new tab after the last one. Pinned tabs always keep the front of the strip.', ctl:{type:'select', key:'newTabPosition', opts:['After the current tab','At the end'], value:'After the current tab'}},
      {t:'New tab opens with', d:'A new tab starts on the Start Page, or on the page you are already looking at — which is the quick way to open two of something side by side. Aviary’s own pages are never carried over.', ctl:{type:'select', key:'newTabShowsPage', opts:['The Start Page','The page I’m on'], value:'The Start Page'}},
      {t:'Tab close button', d:'<b>On hover</b> turns a tab’s icon into a cross when you point at it. <b>Always</b> keeps the cross there, and <b>Never</b> leaves the icon alone — Ctrl+W, the middle button and the tab’s own menu still close it.', ctl:{type:'select', key:'tabCloseButton', opts:['On hover','Always','Never'], value:'On hover'}},
      {t:'Middle-click closes a tab', d:'Press the mouse wheel on a tab to close it.', ctl:{type:'toggle', key:'middleClickCloses', value:true}},
      /* Alpha Build 5 M4.5 — both live (MainWindow.CloseGuard.cs). A private window never
         asks and never stays open: its whole point is that it leaves nothing behind. */
      {t:'Ask before closing a window with several tabs', d:'One stray click on the × should not take six pages with it. Aviary asks first, and says how many are open. Private windows never ask.', ctl:{type:'toggle', key:'warnManyTabs', value:true}},
      {t:'When the last tab closes', d:'Close the window, or keep it open and show the Start Page.', ctl:{type:'select', key:'lastTabCloses', opts:['Close the window','Show the Start Page'], value:'Close the window'}},

      {t:'Show site icons', group:'Toolbar', d:'Show each site’s own icon in tabs and the favourites bar. Turned off, Aviary shows a coloured letter instead and never fetches an icon.', ctl:{type:'toggle', key:'siteIcons', value:true}},
      {t:'Show full address', d:'Show the whole web address in the address bar instead of just the site’s name.', ctl:{type:'toggle', key:'fullUrl', value:false}},
      {t:'Favourites bar', d:'A strip of saved sites under the toolbar. Ctrl+D adds the page you are on.', ctl:{type:'toggle', key:'bookmarksBar', value:false}},
      {t:'Full screen', d:'Press F11 to hide everything but the page, and F11 again to come back. A video you put in full screen fills the whole screen too, and Esc brings it back.', ctl:{type:'none'}}
    ]},

  { id:'content', icon:'content', name:'Content', title:'Content',
    lede:'How websites are shown, and what they are allowed to do. These are rules Aviary applies on this computer; none of them sends anything anywhere.',
    rows:[
      {t:'Default zoom', group:'Pages', d:'Applied to every site that has no zoom of its own.', phase:4, ctl:{type:'select', key:'zoom', opts:['80%','90%','100%','110%','125%','150%'], value:'100%'}},
      /* M6 stage 5 — made real, in three choices. Measured on this engine first: with nothing
         chosen it already behaves as "Stop Media with Sound" (WebViewEnvironment.cs). */
      {t:'Auto-Play', d:'Whether a website may start videos and sounds before you have clicked anything. <b>Stop Media with Sound</b> lets a silent video play — the moving pictures many sites use — and keeps anything with sound waiting for you. <b>Never Auto-Play</b> keeps every video and sound still until you press play.', restart:true, ctl:{type:'select', key:'autoplay', opts:['Allow All Auto-Play','Stop Media with Sound','Never Auto-Play'], value:'Stop Media with Sound'}},

      /* Beta Prep 2 — SitePermissions.cs. Ask is the engine's own question per site, as before;
         Block refuses every site without a question and takes back grants given earlier. */
      {t:'Block pop-ups', group:'What websites may ask for', d:'Stop sites opening windows you did not ask for. Links you click yourself always open.', ctl:{type:'toggle', key:'popups', value:true}},
      {t:'Location', d:'Whether a website may learn where you are. <b>Ask</b> lets each site ask, and you answer for that site alone. <b>Block</b> refuses every site, without a question.', ctl:{type:'select', key:'permLocation', opts:['Ask','Block'], value:'Ask'}},
      {t:'Camera', d:'Whether a website may use your camera, for a video call or a photo. <b>Ask</b> or <b>Block</b>, as above.', ctl:{type:'select', key:'permCamera', opts:['Ask','Block'], value:'Ask'}},
      {t:'Microphone', d:'Whether a website may listen through your microphone. <b>Ask</b> or <b>Block</b>, as above.', ctl:{type:'select', key:'permMicrophone', opts:['Ask','Block'], value:'Ask'}},
      {t:'Notifications', d:'Whether a website may put notifications on your desktop. Most sites that ask want to keep sending you things after you have left. <b>Ask</b> or <b>Block</b>, as above.', ctl:{type:'select', key:'permNotifications', opts:['Ask','Block'], value:'Ask'}},
      {t:'Answers you gave to sites', d:'What you answer when a site asks is remembered for that site, in this profile on this computer. A page without a secure connection is never allowed any of these, a private window’s answers are never saved, and choosing <b>Block</b> above also takes back what sites were allowed before. This forgets every site’s saved answer, so each one asks again.', ctl:{type:'button', cmd:'permissionsReset', label:'Forget every answer', danger:true}},

      {t:'Reader', group:'Reader', d:'Strip an article back to its text. Open it from the “Aa” button inside the address field, or press Ctrl+Shift+R. Aviary offers it only on pages that actually have an article.', ctl:{type:'none'}},
      {t:'Reader font', d:'The typeface Reader sets articles in.', ctl:{type:'select', key:'readerFont', opts:['San Francisco','New York','Athelas','Charter','Georgia','Iowan','Palatino','Seravek','Times New Roman'], value:'New York'}},
      {t:'Reader background', d:'White, Sepia, Grey or Black — independent of the browser’s own theme.', ctl:{type:'select', key:'readerTheme', opts:['White','Sepia','Grey','Black'], value:'White'}},

      {t:'Smallest text size', group:'More about pages', d:'Never draw a website’s text smaller than a size you choose. It is in Accessibility.', ctl:{type:'goto', target:'access', label:'Accessibility'}},
      {t:'Each website’s own zoom, dark websites, Reader everywhere', d:'Three experiments about how pages are shown, each explained in plain words before you switch it on.', ctl:{type:'goto', target:'experimental', label:'Experimental'}}
    ]},

  /* Phase 5 M3 — the ad blocker (FilterEngine.cs, FilterLists.cs, Shields.cs). Brave calls it
     Shields; so does Aviary. Every row here is live. */
  { id:'shields', icon:'shields', name:'Shields', title:'Shields',
    lede:'Aviary’s ad and tracker blocker. It stops ads and trackers before they load — so they never learn you were there — and closes up the empty spaces they leave. The shield in the toolbar shows what it stopped on the page you are on, and lowers Shields for one site that does not work with them. Everything Shields does happens on this computer.',
    rows:[
      {t:'Block ads and trackers', group:'Protection', d:'__AV_BLOCKCOUNT__', ctl:{type:'toggle', key:'blockTrackers', value:true}},
      {t:'How much to block', d:'<b>Standard</b> stops ads and trackers that come from other companies — the ones that follow you from site to site — and leaves what a site serves itself alone. <b>Strict</b> also stops the ones a site runs itself, and warns you before opening a site the lists say exists only to serve ads or track people. Strict can break parts of some sites. A site you give a setting of its own keeps it whatever you choose here.', ctl:{type:'select', key:'blockMode', opts:['Standard','Strict'], value:'Standard'}},
      {t:'What Shields stopped', d:'<span id="shline">Counting…</span>', more:'shieldstats', ctl:{type:'button', cmd:'shieldsStatsReset', label:'Start again', danger:true}},
      {t:'Sites with their own Shields', d:'Sites you gave their own setting, from the shield in the toolbar. Everything else follows <b>How much to block</b>.', more:'shieldsites', ctl:{type:'button', cmd:'shieldsSitesReset', label:'Forget all', danger:true}},

      {t:'Ads', group:'The lists', d:'EasyList: stops ad servers, and hides the boxes ads sit in.', ctl:{type:'toggle', key:'listAds', value:true}},
      {t:'Trackers', d:'EasyPrivacy: stops analytics, tracking pixels and the scripts that follow you from site to site.', ctl:{type:'toggle', key:'listTrackers', value:true}},
      {t:'Cookie notices', d:'EasyList Cookie List: hides the “we value your privacy” banners, and blocks the services that put them there. It hides the banner rather than agreeing to anything — some sites will keep asking. It is mostly hiding rules, so it is the more expensive of the two: with it and Social widgets both on, the hiding script every page runs grows from about 790 KB to 2 MB, and from about 2.5 ms to 9 ms.', ctl:{type:'toggle', key:'listCookies', value:false}},
      {t:'Social widgets', d:'Fanboy’s Social: stops Like, Share and comment widgets, which report the page you are on to their own company whether or not you touch them. Sharing buttons and embedded posts may disappear — which is the point, and sometimes a nuisance.', ctl:{type:'toggle', key:'listSocial', value:false}},
      {t:'Filter lists', d:'<span id="listsline"></span>', more:'lists', ctl:{type:'buttons', items:[{cmd:'listsUpdate', label:'Update now'},{cmd:'filtersRestore', label:'Use the shipped lists'}]}},
      {t:'Keep the lists up to date', d:'Aviary downloads the newest copies of the lists that are switched on, from the people who publish them. Nothing about you is sent — it is the same file for everyone. Off, they stay as they are until you press Update now. New trackers appear all the time, so <b>Weekly</b> is worth having.', ctl:{type:'select', key:'listsAutoUpdate', opts:['Off','Daily','Weekly'], value:'Off'}},

      {t:'My filters', group:'Your own rules', d:'Your own rules, in the same syntax as the lists: <code>||ads.example.com^</code> to stop a host, <code>example.com##.banner</code> to hide something, <code>@@||example.com^</code> to let a site through. One per line; a line starting with <code>!</code> is a note. Aviary says which lines it cannot use. If <b>Allow data collection for improvements</b> is on, what you write here is recorded as you wrote it — you chose that in M4.9; it never leaves this computer.', ctl:{type:'text', key:'customFilters', value:''}},

      {t:'Hide the spaces ads leave', group:'On the page', d:'After an ad is stopped, hide the empty box it sat in, so the page closes up around it. Off, the page keeps its gaps — which is sometimes the better way round, on a site whose layout depends on them.', ctl:{type:'toggle', key:'cosmeticHiding', value:true}},
      {t:'Show the number on the shield', d:'The small count on the toolbar shield, showing how many things were stopped on the page you are on. Off, the shield is still there and still stops them.', ctl:{type:'toggle', key:'shieldBadge', value:true}},
      {t:'Warn before ad and tracker sites', d:'In Strict only: when a site is on the lists as one that exists to serve ads or track people, Aviary shows a warning instead of opening it, with a way to open it anyway. Off, Strict blocks what those sites load but opens them.', ctl:{type:'toggle', key:'strictWarning', value:true}},

      /* M6 stage 4: these were promises here since M3; each is now ONE switch, in Experimental. */
      {t:'Stronger fingerprint protection', group:'Stronger, as experiments', d:'A tiny, per-site difference in how Aviary draws and plays for the scripts that identify a browser, and a plainer answer about its hardware.', ctl:{type:'goto', target:'experimental', label:'Experimental'}},
      {t:'Block scripts from other sites', d:'Refuse scripts a page loads from anywhere but its own site. It breaks a great many sites, which is why it is its own switch and not part of Strict.', ctl:{type:'goto', target:'experimental', label:'Experimental'}},
      {t:'Stop a site’s own link-click pings', d:'Shields already stops click pings that go to other companies; this stops the site’s own too.', ctl:{type:'goto', target:'experimental', label:'Experimental'}},

      {t:'Links and connections', group:'The rest of your protection', d:'Tracking taken off links, tracking redirects skipped, third-party cookies refused and secure connections first are all in Privacy and security.', ctl:{type:'goto', target:'privacy', label:'Privacy and security'}},
      {t:'Safety Check', d:'Every protection, Shields included, read back in one list with a button to fix anything that could be safer.', ctl:{type:'goto', target:'safety', label:'Run Safety Check'}},
      {t:'Block this element', d:'Point at anything on a page and hide it for good, the way uBlock Origin’s picker does.', phase:6, ctl:{type:'none'}}
    ]},

  /* Beta Prep 3 — Wally Secure Enclave, built in (Enclave.cs, MainWindow.Enclave.cs). Its own page because it is
     not about ads: Shields is for what a site shows you, this is for what a site tries to do to you. */
  { id:'enclave', icon:'enclave', name:'Wally Secure Enclave', title:'Wally Secure Enclave',
    lede:'Stops sites and requests that are trying to do harm: fake sign-in pages, names made to look like a real one, pages that reach for your router, downloads in disguise and commands hidden on your clipboard. Shields is for ads and trackers; this is for the rest. All of it is checked on this computer, and nothing about what you open is sent anywhere. It cannot catch everything, so a page it lets through is not a promise.',
    rows:[
      {t:'Stop harmful sites', group:'What it checks', d:'Checks each address before it opens. A site on a list of harmful sites, or with a name made to look like a well-known one, shows a warning in its place, with the reason and a way to open it anyway. This is the main switch: off, nothing on this page works.', ctl:{type:'toggle', key:'enclave', value:true}},
      {t:'Stop what pages load in the background', d:'A page can load parts from harmful sites, or quietly reach for your router and other devices at home. Those are refused while the page itself stays open. The shield in the toolbar shows when it happened. A site that talks to a program on this computer on purpose may need to be let through there.', ctl:{type:'toggle', key:'enclaveBackground', value:true}},
      {t:'Check downloads', d:'Asks before saving a file that is not what its name says (a program dressed as a PDF), a program sent without encryption, or anything from a listed site. Microsoft Defender SmartScreen still checks every download as well.', ctl:{type:'toggle', key:'enclaveDownloads', value:true}},
      {t:'Check commands that pages copy', d:'Some fake “I am not a robot” pages put a hidden command on your clipboard and ask you to paste it into Windows. When a page in Aviary does that, the command is taken off again, and you can put it back. Only text copied from a page is looked at, never what you copy in other programs.', ctl:{type:'toggle', key:'enclaveCopies', value:true}},

      {t:'Stopped since Aviary opened', group:'What it did', d:'<span id="enccounts">Counting…</span>', ctl:{type:'none'}},
      {t:'Sites you let through', d:'These are not checked, and neither is what they load. Letting a page on a shared address through never lets the others on it through.', more:'encsites', ctl:{type:'button', cmd:'enclaveStopAllowingAll', label:'Check all again', danger:true}},

      {t:'The list of harmful sites', group:'What it knows', d:'<span id="enclists">Reading…</span>', more:'enclists', ctl:{type:'none'}},
      {t:'What it cannot do', d:'It checks Aviary, not your other browsers and programs. It cannot see which network a site is in, or whether a name secretly leads into your home, and most harmful sites are too new to be on any list.', ctl:{type:'none'}}
    ]},

  { id:'privacy', icon:'privacy', name:'Privacy and security', title:'Privacy and security',
    lede:'What Aviary keeps, what it tells websites about you, and what it refuses to tell them. Every switch on this page does what it says — nothing here is for show — and nothing on it is sent to Aviary’s maker. Blocking ads and trackers has its own page: Shields.',
    rows:[
      {t:'Safety Check', group:'At a glance', d:'Every protection on this page and in Shields, checked in one list, with a button to fix anything that could be safer.', ctl:{type:'goto', target:'safety', label:'Run Safety Check'}},
      {t:'Privacy Policy', d:'Read what this build stores, what optional diagnostics record, the Microsoft services involved, and what would need separate consent before future account reporting.', ctl:{type:'goto', target:'privacyPolicy', label:'Read policy'}},

      /* Phase 5 M2 — privacy that actually works. The rows marked restart:true are
         switches in the browser engine itself, read once when Aviary starts; the page shows a
         note when the saved value differs from what the running engine started with. */
      {t:'Block third-party cookies', group:'Tracking', d:'Refuses cookies from sites other than the one you are on — the way ads follow you from one site to the next. Sign-in buttons from other sites may ask you to sign in again.', restart:true, ctl:{type:'toggle', key:'thirdPartyCookies', value:true}},
      {t:'Ask sites not to sell or share my data', d:'Sends Global Privacy Control with every request and tells every page’s scripts too. It replaced Do Not Track, and in some places the law requires sites to honour it. One exception: a page some sites ask the browser to load early, through a note sent with the page, goes without it. Aviary stops early loads a page asks for in its own code, which covers most of them.', restart:true, ctl:{type:'toggle', key:'gpc', value:true}},
      {t:'Remove tracking from links', d:'Takes click identifiers such as fbclid and gclid, and utm_ campaign tags, off any link that takes you to a different site — before that site ever sees them. “Copy Link” removes them too.', ctl:{type:'toggle', key:'stripTracking', value:true}},
      /* Beta Prep 2 — BounceTracking.cs. */
      {t:'Skip tracking redirects', d:'Links on Facebook, Instagram, Google, YouTube, Reddit and others do not go straight to the page. They go through the company’s own redirect page first, which notes the click — and often who clicked — and only then sends you on. Where the real address is written in the link, Aviary goes straight there and the redirect page is never asked for. Services that scan a link for danger before letting you through are left alone.', ctl:{type:'toggle', key:'skipBounces', value:true}},
      {t:'Block link tracking pings', d:'Stops the extra audit request attached to a clicked link, including pings to the same site. The link still opens. Applies while Shields is up; ordinary page requests and background save requests are left to the filter lists.', ctl:{type:'toggle', key:'blockLinkPings', value:true}},
      {t:'Send less about where you came from', d:'When a page links to or loads something from another site, that site learns only which site you came from — never the page you were reading.', ctl:{type:'toggle', key:'trimReferrer', value:true}},

      {t:'Always use a secure connection', group:'Connections', d:'Asks every site for HTTPS first. If a site has no secure version, Aviary says so and you can choose to continue — a choice it then remembers for that site, and that Safety Check can forget. Your own computer and local network are left alone.', ctl:{type:'toggle', key:'httpsOnly', value:true}},
      {t:'Hide my local network address', d:'Stops websites reading your computer’s address on your home or office network through video-calling features. Video calls still work.', restart:true, ctl:{type:'toggle', key:'webrtcProtect', value:true}},
      {t:'Identify as Safari', d:'Sends Safari’s user agent so sites serve their Safari code paths, and hides the extra details a Chromium browser would hand to page scripts. The engine underneath is still Chromium, so a determined site can tell. Applies to pages you load from now on. YouTube is the exception: its player stops with “Something went wrong” when it is told Safari over this engine, so it is always shown Aviary’s own identity.', ctl:{type:'toggle', key:'safariUa', value:true}},
      {t:'Camera, microphone, location and notifications', d:'What websites may ask for is in Content, where each can be set to ask or be blocked outright.', ctl:{type:'goto', target:'content', label:'Content'}},

      {t:'Private window', group:'What this computer keeps', d:'A window that forgets: pages, searches, cookies and site data from it are gone when you close it, and nothing about it is recorded. Ctrl+Shift+N opens one.', ctl:{type:'button', cmd:'privateWindow', label:'Open'}},
      {t:'Website data', d:'Cookies and storage each site you have visited has kept in this profile, with a way to remove any one site’s.', more:'sitedata', ctl:{type:'button', cmd:'siteData', label:'Show'}},
      {t:'Forgetful sites', d:'Sites Aviary forgets on its own — their cookies and everything they store — when you close their last tab, or a set time after. Stay signed in where you want to be; be a stranger everywhere else. Choose it for a site from the <b>shield</b> in the toolbar.<span class="fg" id="forgetlist"></span>', ctl:{type:'none'}},
      {t:'Clear browsing data', d:'History, cookies and cached files kept in this profile.', phase:4, ctl:{type:'button', cmd:'clearData', label:'Clear…'}},
      {t:'Cached site icons', d:'__AV_ICONCACHE__', ctl:{type:'button', cmd:'clearFavicons', label:'Clear'}},
      {t:'Privacy Report shows', d:'What the Start Page’s Privacy Report counts: the last seven days, or everything since Aviary started counting. Bandwidth and time saved are estimates — each blocked request is counted at a typical size for its kind and 50 ms of loading.', ctl:{type:'select', key:'privacyRange', opts:['Last 7 days','All time'], value:'Last 7 days'}},

      /* Diagnostics — PHASE5-PLAN.md M1. Deliberately at the BOTTOM of Privacy and deliberately
         blunt: it records every address, title and search, and the row has to say so in those
         words. Live, not phase-gated: it works now, and every later milestone is measured by it. */
      {t:'Allow data collection for improvements', group:'Improvement data, kept on this computer only', d:'Records everything Aviary does — every web address you visit, every page title and every search, every request and blocked tracker, every button you press, every error and crash — into a folder on this computer, so problems can be found and fixed. <b>It never leaves this computer.</b> Off until you switch it on.', ctl:{type:'toggle', key:'improvementCollection', value:false}},
      {t:'What Aviary collects', d:'All sixteen categories below. Form submissions, cookie values and clipboard contents are not separate diagnostic sources. The page error filter checks current form text locally, including password inputs, to mask errors; field values are not separately recorded. Secret masking is best effort: addresses, titles and errors can still contain sensitive details. Read the Privacy Policy before sharing any records.', more:'diag', ctl:{type:'none'}},
      {t:'Also measure frame timing', d:'How smoothly Aviary draws, once a minute: how many frames, the usual gap between them, and how many were slow. <b>Off even while collection is on, and it should stay off unless you are chasing a stutter.</b> Windows only offers per-frame times to a program that asks the graphics card to redraw <i>continuously</i> — so measuring smoothness this way is the one measurement in Aviary that costs the very thing it is measuring. Everything else here is free. The figures are marked, so a session measured this way is never compared against a normal one.', ctl:{type:'toggle', key:'frameTiming', value:false}},
      {t:'Collected data', d:'<span id="diagstatus"></span><span class="path" id="diagpath"></span>', ctl:{type:'buttons', items:[{cmd:'diagOpen', label:'Open folder'}, {cmd:'diagDelete', label:'Delete…', danger:true}]}}
    ]},

  { id:'privacyPolicy', icon:'privacy', name:'Privacy Policy', title:'Privacy Policy', policy:true,
    lede:'How this build handles your information. Available offline.', rows:[] },

  /* M4.9 — Safety Check (SafetyCheck.cs): the settings Aviary already holds, read back as a list of
     what is safe, what could be safer, and what is a choice worth knowing about. */
  { id:'safety', icon:'safety', name:'Safety Check', title:'Safety Check', safety:true,
    lede:'Everything on this page is a setting you can already find elsewhere in Settings, or something Aviary already knows — gathered in one place, with a button to fix anything that could be safer. It runs each time you open this page; nothing is sent anywhere.',
    rows:[] },

  { id:'search', icon:'search', name:'Search engine', title:'Search engine',
    lede:'Where the address bar sends anything that is not a web address.',
    rows:[
      {t:'Search engine', d:'Used when what you type is not a web address. DuckDuckGo, Brave Search, Startpage, Mojeek and Ecosia say they keep no profile of you; Bing and Google do. Startpage and Mojeek sometimes check you are not a robot before the first search.', ctl:{type:'select', key:'searchEngine', opts:ENGINES.map(function(e){ return e.name; }), value:'DuckDuckGo'}},
      /* Live since M4. Its words name the engine chosen above and change with it (suggestRow). */
      {t:'Search suggestions from the engine', d:'<span id="sgtext"></span>', ctl:{type:'toggle', key:'suggest', value:false}}
    ]},

  { id:'ext', icon:'ext', name:'Extensions', title:'Extensions',
    lede:'Not in version one, and that is a decision rather than an omission.',
    rows:[
      {t:'Extension support', d:'Extensions mean an update treadmill, a permissions model and a store. Aviary is about getting the browser itself right first. Revisit after beta.', never:'Not in v1', ctl:{type:'none'}}
    ]},

  { id:'autofill', icon:'autofill', name:'Autofill and passwords', title:'Autofill and passwords',
    lede:'Saved details for forms and sign-ins.',
    rows:[
      {t:'Offer to save passwords', d:'When you sign in to a site, Aviary offers to remember the password and fills it in next time. Passwords stay in this profile on this computer, encrypted with your Windows account, and a private window never saves one.', ctl:{type:'toggle', key:'savePasswords', value:false}},
      {t:'Saved passwords', d:'Delete every password Aviary has saved. Sites will ask you to sign in again.', ctl:{type:'button', cmd:'clearPasswords', label:'Remove\u2026', danger:true}},
      {t:'Suggest what you have typed before', d:'Remembers what you type into forms \u2014 names, addresses, search boxes \u2014 and offers it again next time. Kept in this profile on this computer. Off by default.', ctl:{type:'toggle', key:'formAutofill', value:false}},
      {t:'Saved form entries', d:'Forget everything the switch above has remembered.', ctl:{type:'button', cmd:'clearFormData', label:'Clear'}},
      {t:'Addresses and payment', d:'Card and address autofill.', never:'After beta', ctl:{type:'none'}}
    ]},

  { id:'lang', icon:'lang', name:'Languages', title:'Languages',
    lede:'What Aviary asks sites for.',
    rows:[
      /* M6 stage 5 — made real. Only languages the engine has words of its own for can be sent: it
         ignored Cebuano and English (Philippines), measured, so they are not offered. */
      {t:'Preferred language', d:'The language Aviary asks websites for when they offer more than one — and the one the browser engine uses for its own words on pages, like form hints and date pickers. It can only be a language the engine speaks: it cannot ask for Cebuano.', restart:true, ctl:{type:'select', key:'language', opts:['Same as Windows','English (United States)','English (United Kingdom)','Filipino'], value:'Same as Windows'}},
      {t:'Offer to translate pages', d:'', never:'After beta', ctl:{type:'toggle', key:'translate', value:false}}
    ]},

  { id:'down', icon:'down', name:'Downloads', title:'Downloads',
    lede:'Where files land, and how long the list in the Downloads button remembers them.',
    rows:[
      /* The path is filled in by script, NOT substituted into this string. A Windows path
         dropped into a JS string literal loses its separators the moment the escape parser
         sees \F or \D or \t, and no amount of HTML-encoding helps — backslashes are not an
         HTML problem. Set as textContent below, from a JSON-encoded global. */
      {t:'Location', d:'<span class="path" id="dlpath"></span>', ctl:{type:'button', cmd:'downloadDir', label:'Change…'}},
      {t:'Ask where to save each file', d:'Windows’ Save window comes up before each download begins, so you can name the file and put it anywhere. Otherwise everything goes to the folder above. The Save window opens where you last saved.', ctl:{type:'toggle', key:'askDownload', value:false}},
      /* Alpha Build 5 M5 - Safari's own preference, with Safari's own default (Downloads.cs). */
      {t:'Remove download list items', d:'When a finished download leaves the list. <b>Only the list</b> — the file itself stays where it is, whichever you choose.', ctl:{type:'select', key:'downloadHistory', opts:['After one day','When Aviary quits','Upon successful download','Manually'], value:'After one day'}},
      {t:'Ask before opening a downloaded program', d:'Programs, installers, scripts and disk images opened from the Downloads list ask first. Windows has nothing like the Mac’s Gatekeeper; this is the closest a browser can come.', ctl:{type:'toggle', key:'warnExecutables', value:true}},
      {t:'Clear the download list', d:'Takes every finished download off the list. The files are not touched, and nothing still downloading is stopped.', ctl:{type:'button', cmd:'clearDownloads', label:'Clear'}},
      {t:'Open “safe” files after downloading', d:'Aviary never opens a file by itself. Safari once had a switch for this, on by default — it is how a browser turns a download into something that runs. It is not offered.', ctl:{type:'none'}}
    ]},

  { id:'access', icon:'access', name:'Accessibility', title:'Accessibility',
    lede:'Aviary follows the Windows contrast themes; both looks have a high-contrast palette built in. Windows’ own scrollbars are always visible in Aviary — the thin overlay kind is not used, so there is nothing here to switch.',
    rows:[
      /* Alpha Build 5 M4.5 — all four of these are live. Text size goes through the same CSS
         zoom the website zoom uses (BrowserTab.ApplyZoom), so Reader and the error pages get it
         too; underlined links are one adopted stylesheet (ReadingAids.cs); the focus ring is a
         data attribute on Aviary’s own pages and the focus-visual resources in its interface. */
      {t:'Text size for Aviary’s own pages', d:'Settings and the Start Page — the two pages Aviary writes itself. Reader has its own size in the <b>Aa</b> menu, and websites keep the zoom you set for them in Appearance.', ctl:{type:'select', key:'pageTextSize', opts:['Default','Large','Larger','Largest'], value:'Default'}},
      {t:'Underline links on websites', d:'A great many sites mark their links with colour alone, which does not show at all if you cannot tell those colours apart. This puts the line back, on every site.', ctl:{type:'toggle', key:'underlineLinks', value:false}},
      {t:'Show keyboard focus clearly', d:'A thick ring in the accent colour around whatever the keyboard is on — in Aviary’s toolbar and menus, and on its own pages. Only for the keyboard: clicking something never draws it.', ctl:{type:'toggle', key:'focusRing', value:false}},
      {t:'Reduce motion', d:'Turns off Aviary’s own animations — tabs, the sidebar, panels, Settings and the Start Page — so things appear in place instead of moving there. Aviary reads your Windows animation setting the first time it runs, so this usually starts where you want it. Since M4.5 it tells websites too, which stops their own animations where they honour it; that half needs a restart.', restart:true, ctl:{type:'toggle', key:'reduceMotion', value:false}},
      /* Alpha Build 5 M4.6 — Grant asked for this here, by this name. Both icons ship; the one
         inside the .exe is the blue tile, which is why Explorer keeps showing that one. */
      {t:'App Icon', d:'Which of Aviary’s two icons the <b>taskbar button</b> and <b>Alt-Tab</b> wear — the change is immediate, and the tile below shows which you are on. Aviary draws its own title bar, so there is no icon inside the window itself. The <b>Desktop shortcut and Explorer keep the blue one</b>: that icon lives inside the program file and cannot change while Aviary is running.' + ICON_TILES, ctl:{type:'select', key:'appIcon', opts:['Blue tile','Glass tile'], value:'Blue tile'}},
      {t:'Keyboard shortcuts', d:'Every shortcut Aviary knows. The keys work on a page as well as in the browser: Aviary reads them before a website can swallow them. The link clicks are the other way round on purpose — a website that handles its own clicks, as web apps do, keeps them.', more:'keys', ctl:{type:'none'}},
      /* M6 stage 5 — made real through the engine's own setting, the one Chrome and Edge have
         (EnginePreferences.cs): CSS cannot say "at least" without flattening every size. */
      {t:'Minimum font size', d:'Never draw text on a website smaller than this. Text below the size grows to it; everything bigger stays as it is. A page built around very small text may wrap differently.', restart:true, ctl:{type:'select', key:'minFont', opts:['None','12px','14px','16px','18px'], value:'None'}},
      {t:'Read pages aloud', d:'Have Aviary read an article out, with the words marked as it goes.', phase:6, ctl:{type:'none'}},
      {t:'Larger toolbar and tabs', d:'Bigger buttons and taller tabs, for touch and for anyone who finds them small.', phase:6, ctl:{type:'none'}},
      {t:'Colour filters for web pages', d:'Adjust the colours of every page for colour blindness.', phase:7, ctl:{type:'none'}}
    ]},

  { id:'system', icon:'system', name:'System', title:'System',
    lede:'How Aviary uses the machine.',
    rows:[
      /* M6 stage 5 — made real: off starts the engine with --disable-gpu (WebViewEnvironment.cs). */
      {t:'Hardware acceleration', d:'Let the graphics card draw pages. Turning it off is a troubleshooting step, not an optimisation: the processor draws instead, 3D on websites gets much slower, and the few sites built on WebGPU will not run. Try it when pages flicker, go black or draw wrongly.', restart:true, ctl:{type:'toggle', key:'gpu', value:true}},
      /* M6 stage 5: phase:6, not 5 — PHASE5-PLAN keeps it for Phase 6, and "Later in AB5" promised otherwise. */
      {t:'Continue running in the background', d:'Keep Aviary alive after the last window closes.', phase:6, ctl:{type:'toggle', key:'background', value:false}},
      {t:'Memory saver', d:'How hard Aviary works to give memory back. Background tabs always drop their memory priority, and a tab you have not looked at for a while is <b>put to sleep</b> — which really does hand its memory back, a heavy page can be holding hundreds of megabytes. A sleeping tab wakes the moment you click it, on the page you left.<br><b>Chill</b> sleeps a tab after an hour. <b>Balanced</b> after half an hour. <b>Aggressive</b> after five minutes, and lets go of every background tab as soon as you minimise the window. <b>Off</b> never sleeps anything.<br>A tab <b>playing sound or video is never put to sleep</b> — the engine itself refuses — and neither is the tab you are on, one of Aviary’s own pages, or anything in a private window. Performance lists which tabs are asleep.', ctl:{type:'select', key:'memorySaver', opts:['Off','Chill','Balanced','Aggressive'], value:'Balanced'}},
      {t:'Experimental features', d:'Unfinished features you can switch on, each one explained in plain words: what it does, and what might happen. None of them can make Aviary less safe.', ctl:{type:'goto', target:'experimental', label:'Open Experimental'}}
    ]},

  /* M6: the Experimental menu. Each row has a name a person would say out loud, what it does
     (d), what might happen (might), and a badge (exp: safe | looks | privacy). What a switch
     DOES to the engine is fixed in Experiments.cs - never here, never in settings.json - and
     every one was measured on this engine before it was offered (tools/test/switch-probe.ps1).
     The names must match Experiments.cs; settings-audit.js checks. */
  { id:'experimental', icon:'experimental', name:'Experimental', title:'Experimental', experimental:true,
    lede:'These are unfinished features. Some might make a website look wrong. <b>None of them can make Aviary less safe</b> — anything that would weaken its protection is left out on purpose, whoever asks for it.',
    rows:[
      {t:'Turn off smooth scrolling', group:'Speed and memory', exp:'safe', restart:true,
       d:'Pages jump straight to where you scroll, instead of gliding there. Some people find it calmer, and long pages can feel quicker.',
       might:'Scrolling can feel jumpy, and it is easier to lose your place while reading.',
       ctl:{type:'toggle', key:'exp.smoothScrollOff', value:false}},
      {t:'Open pinned tabs only when clicked', group:'Speed and memory', exp:'safe', restart:true,
       d:'Your pinned tabs still come back every time Aviary starts, with their icons — but each one only starts loading the first time you click it. Aviary opens sooner and uses less memory until you need them.',
       might:'The first click on a pinned tab takes a moment while it loads, and until then it cannot show new messages or play anything.',
       ctl:{type:'toggle', key:'exp.pinnedOnClick', value:false}},
      {t:'Mute tabs in the background', group:'Speed and memory', exp:'safe',
       d:'Only the tab in front of each window can make a sound. Switch to a tab and you hear it again. A video you have popped out into its own small window keeps its sound — unless it plays inside a frame on the page, such as a video from another site shown in an article, which goes quiet with its tab for now. Works at once.',
       might:'Music or a call playing in another tab goes quiet the moment you switch away from it.',
       ctl:{type:'toggle', key:'exp.muteBackground', value:false}},
      {t:'Make every website dark', group:'Looks', exp:'looks',
       d:'Websites that only come in light colours are turned dark by the browser engine, so a dark screen stays dark at night. It works at once, in every open tab. Aviary’s own pages — Settings, the Start Page — and Reader keep their own look.',
       might:'Some pictures, logos and charts can come out in the wrong colours, and the odd site may be hard to read.',
       ctl:{type:'toggle', key:'exp.darkWebsites', value:false}},
      /* M6 stage 3 — tabs and looks. None is an engine switch; all work at once. */
      {t:'Tint the toolbar to match the page', group:'Looks', exp:'safe',
       d:'The toolbar and the tab strip take on the colour a website chooses for itself, as Safari can, so the window around a page matches it. Pages that choose no colour, Aviary’s own pages, Reader, and pages “Make every website dark” is darkening keep the usual look. Works at once.',
       might:'A bright page colour makes the toolbar just as bright.',
       ctl:{type:'toggle', key:'exp.tintToolbar', value:false}},
      {t:'Thin scrollbars on websites', group:'Looks', exp:'looks',
       d:'Scroll bars on websites are drawn narrower — 10 pixels instead of 15 — so a little more of every page fits. A site that sets its own scroll bar width or colour keeps it. Works at once.',
       might:'A thin bar is a smaller thing to grab. A site that draws its scroll bars the older way can show plain thin ones instead of its own.',
       ctl:{type:'toggle', key:'exp.thinScrollbars', value:false}},
      {t:'Remember each website’s zoom', group:'Looks', exp:'safe',
       d:'Zooming in or out — Ctrl with + or −, or the Aa menu — changes only the website in front, and Aviary remembers it for that site. Every other site stays at your default zoom (Content → Default zoom). A private window forgets what you set there when it closes.',
       might:'A site you zoomed long ago still opens zoomed. Clear Browsing Data forgets every site’s zoom, and switching this off puts every site back on the default.',
       ctl:{type:'toggle', key:'exp.siteZoom', value:false}},
      {t:'Use Reader on every article', group:'Looks', exp:'looks',
       d:'Any page Aviary can read as an article opens in Reader by itself — the words in your chosen font, without the clutter. It is “Use Reader Automatically” from the Aa menu, for every site at once. Hide Reader in the Aa menu shows the page the way the site made it.',
       might:'A page that is not really an article, such as a shop or a forum, can open in Reader too — Hide Reader brings it back.',
       ctl:{type:'toggle', key:'exp.autoReader', value:false}},
      {t:'Show a preview when you point at a tab', group:'Tabs', exp:'safe',
       d:'Rest the pointer on a tab to see a small picture of its page, as it looked when you last left it, above its name. The tab in front has no picture — you can already see it.',
       might:'Each picture takes a little memory while its tab is open. A tab you have not looked at yet has no picture.',
       ctl:{type:'toggle', key:'exp.tabPreview', value:false}},
      {t:'Switch to a tab that is already open', group:'Tabs', exp:'safe',
       d:'Type or paste an address one of your tabs already shows, press Enter, and Aviary takes you to that tab instead of opening the page a second time. A new, empty tab you typed it into closes.',
       might:'You cannot open the same address twice from the address bar while this is on; links on a page still can.',
       ctl:{type:'toggle', key:'exp.switchToTab', value:false}},
      {t:'Pop a playing video out when you switch tabs', group:'Tabs', exp:'safe',
       d:'Leave a tab where a video is playing with its sound on, and the video carries on in a small window of its own; go back to the tab and it returns to the page. With “Mute tabs in the background” on, the popped-out video keeps its sound.',
       might:'Some sites do not allow it, and then the video plays on unseen in its tab. The small window stays above your other windows until you go back or close it.',
       ctl:{type:'toggle', key:'exp.videoPopOut', value:false}},
      {t:'Close tabs you have not looked at in a week', group:'Tabs', exp:'safe',
       d:'A tab you have left open and not looked at for seven days closes by itself. Pinned tabs, tabs playing sound and the tab in front never do, and the pages kept in your tab groups are not touched.',
       might:'A tab you meant to come back to can close — its page is still in History. It only counts while Aviary stays open, because ordinary tabs do not come back after Aviary closes anyway.',
       ctl:{type:'toggle', key:'exp.closeOldTabs', value:false}},
      {t:'Double-click below your tabs for a new tab', group:'Tabs', exp:'safe',
       d:'With your tabs down the side, double-click the empty space below them to open a new tab. Tabs along the top always fill their bar, so there it has no empty space to use.',
       might:'A double-click that misses the last tab opens a new one.',
       ctl:{type:'toggle', key:'exp.dblClickNewTab', value:false}},
      /* M6 stage 4 — privacy. All work at once. The two that stop requests go through Shields, so a site
         you have turned Shields off for is left alone, and what they stop is listed with the rest. */
      {t:'Forget everything when Aviary closes', group:'Privacy', exp:'safe',
       d:'When you close Aviary, every website’s cookies and everything websites have saved on this computer are cleared — as if you had never been there. Your history, bookmarks, passwords and downloads are kept. A site you set to “Never” in Forgetful browsing (the shield in the address field) keeps its sign-in.',
       might:'You are signed out of every website each time you close Aviary, except the ones you keep, and sites load a little slower the first time after, with nothing saved to reuse.',
       ctl:{type:'toggle', key:'exp.forgetOnClose', value:false}},
      {t:'Strip even more tracking from links', group:'Privacy', exp:'looks',
       d:'Aviary already takes Brave’s list of tracking codes off links that lead to another site. This adds a second, longer list — Google’s newer ad codes, Google Analytics’ own visitor number, and the codes Mailchimp, LinkedIn, Facebook, Pinterest, Reddit, Adobe and others add to follow a click.',
       might:'Now and then a link can lose a part a site uses: a shop may not see which campaign sent you there.',
       ctl:{type:'toggle', key:'exp.moreLinkCleaning', value:false}},
      {t:'Block scripts from other websites', group:'Privacy', exp:'looks',
       d:'A page may run its own scripts, but none that it loads from another website — the way most tracking, many adverts and a lot of embedded extras arrive. Pictures and styles from other sites still load. Part of Shields: a site you turn Shields off for runs everything.',
       might:'It breaks a great many sites: logins through another company, videos and maps embedded from elsewhere, comments, payment pages. Turn Shields off for a site that needs them.',
       ctl:{type:'toggle', key:'exp.thirdPartyScripts', value:false}},
      {t:'Stronger fingerprint protection', group:'Privacy', exp:'looks',
       d:'Scripts can recognise a browser without cookies, from how it draws a picture or plays a sound and from its hardware. Aviary adds a tiny difference to those drawings and sounds — different for every website and every time Aviary starts, the same within a visit — and gives a plainer answer about the graphics card, the processor and the memory. From the next page you open.',
       might:'A site that reads back its own drawings, such as a photo editor, can come out a hair different. Scripts running in the background of a page (web workers) still see the real values.',
       ctl:{type:'toggle', key:'exp.fingerprint', value:false}},
      {t:'Stop link-click pings', group:'Privacy', exp:'safe',
       d:'When you click some links, the site quietly tells a server which link you clicked — a “ping” sent alongside the click. Shields already stops the ones that go to other companies; this stops the site’s own too. Part of Shields, so a site you turn Shields off for is left alone.',
       might:'Nothing you can see: links still open exactly as before. A site simply learns less about which of its links you use.',
       ctl:{type:'toggle', key:'exp.noPings', value:false}},
      {t:'Show speed and memory on top of pages', group:'Troubleshooting', exp:'safe',
       d:'A small readout in the corner of every window: how much memory Aviary and the tab in front are using, and how busy the processor and graphics card are. The same figures as the Performance page, updated as often as that page’s “How often to measure” says. Aviary draws it over the page, so websites cannot see it, and it never gets in the way of a click. Works at once.',
       might:'It covers a little of the page’s bottom corner, and measuring costs a little processor time of its own, as the Performance page does while it is open. A screen reader cannot read the corner readout; the Performance page shows the same figures in a form it can.',
       ctl:{type:'toggle', key:'exp.perfOverlay', value:false}},
      {t:'Turn off video hardware decoding', group:'Troubleshooting', exp:'safe', restart:true,
       d:'Videos are unpacked by the processor instead of the graphics card. Only worth trying if videos flicker, show green blocks, or freeze while the sound carries on.',
       might:'Videos use more of the processor and more power, and very large or fast videos may stutter.',
       ctl:{type:'toggle', key:'exp.noVideoDecode', value:false}}
    ]},

  { id:'reset', icon:'reset', name:'Reset settings', title:'Reset settings',
    lede:'Put everything on this page back the way it started.',
    rows:[
      {t:'Restore defaults', d:'Your history, cookies and downloads are not touched.', ctl:{type:'button', cmd:'reset', label:'Reset settings', danger:true}}
    ]},

  { id:'updates', icon:'updates', name:'Updates', title:'Updates', updates:true,
    lede:'The build you are on, what every build brought, and what is coming. All of it is part of Aviary itself — this page never goes online to check for anything.',
    rows:[
      {t:'Automatic updates', d:'For now, each new build replaces the copy of Aviary on your desktop. Updates arrive with the installer.', phase:6, ctl:{type:'none'}}
    ]},

  /* Alpha Build 5 M4.5 — StorageUsage.cs measures every file under Aviary's folder and its profile
     when this pane opens; the categories add up to the total exactly. */
  { id:'storage', icon:'storage', name:'Storage Usage', title:'Storage Usage', storage:true,
    lede:'A live view of Aviary’s program files and this profile. Expand a category for exact byte counts and its largest items. Measurements refresh while this page is visible; files can change during each scan.',
    rows:[] },

  /* Alpha Build 5 M4.5 — live figures from LiveStats.cs, pushed once a second, only while this
     pane is on screen in the visible Settings tab. Nothing here is recorded. */
  { id:'perf', icon:'perf', name:'Performance', title:'Performance', perf:true,
    lede:'Live readings for Aviary and its browser engine. Select a card, tab or process to see what its figures mean. Shared processes and unavailable readings are identified; this page does not record its samples.',
    rows:[
      /* M4.6 — the rate LiveStats samples at. Since M6 (bug 92) a change takes effect at once
         (LiveStats.Retime), and the foot of the page says the rate the sampler is really using. */
      {t:'How often to measure', d:'Slower costs Aviary less and steadies the lines; faster catches a spike you would otherwise miss. The figures at the bottom of this page say what the measuring itself costs.', ctl:{type:'select', key:'perfInterval', opts:['Every second','Every 2 seconds','Every 5 seconds'], value:'Every second'}}
    ] },

  /* Beta Prep 2 — Legal (LegalTexts.cs). Grant read and approved every word before it shipped; the
     two documents open as panes of their own (parent:'legal' keeps them out of the side menu). */
  { id:'legal', icon:'legal', name:'Legal', title:'Legal',
    lede:'The agreement between you and Aviary’s maker, in plain words. All of it is part of Aviary itself and can be read offline.',
    rows:[
      {t:'Terms of Use', d:'The rules for using Aviary: it is free, it comes as it is with no guarantee, and you are responsible for what you browse and download. Revision <span class="inl" id="lg-terms-rev"></span>.', ctl:{type:'goto', target:'terms', label:'Read'}},
      {t:'Privacy Policy', d:'What Aviary keeps on this computer, what it never sends, and which other services are involved. Revision <span class="inl" id="lg-policy-rev"></span>.', ctl:{type:'goto', target:'privacyPolicy', label:'Read'}},
      {t:'Copyright notice', d:'Who owns Aviary, what you may do with it, and what belongs to other people. Revision <span class="inl" id="lg-copy-rev"></span>.', ctl:{type:'goto', target:'copyright', label:'Read'}},
      {t:'Your agreement', d:'<span id="lg-agreed"></span>', ctl:{type:'none'}}
    ]},
  { id:'terms', icon:'legal', name:'Terms of Use', title:'Terms of Use', doc:'terms', parent:'legal',
    lede:'The rules for using Aviary. Available offline.', rows:[] },
  { id:'copyright', icon:'legal', name:'Copyright notice', title:'Copyright notice', doc:'copyright', parent:'legal',
    lede:'Who owns Aviary and what you may do with it. Available offline.', rows:[] },

  { id:'about', icon:'about', name:'About Aviary', title:'About Aviary', about:true,
    lede:'A browser for Windows 11 that puts your privacy and safety first.', rows:[] }
];

function control(row){
  var c = row.ctl || {type:'none'};

  /* ONE number decides both the badge and whether the control is live. A row due in the
     build you are already on says "Later in AB5" — "Alpha Build 5" on a switch you cannot
     use, in Alpha Build 5, would read as broken. */
  var pending = row.never ? row.never
              : (row.quik && !QUIK.on) ? 'Needs Quik'
              : (row.phase && row.phase > PHASE)
                  ? (row.phase === (BUILD.phaseNumber | 0) ? 'Later in ' + codeOf(row.phase) : nameOf(row.phase))
                  : null;
  var badge = pending ? '<span class="soon">' + pending + '</span>' : '';

  if (c.key){
    /* Record the literal default BEFORE the saved value is applied over it. */
    if (!(c.key in SEED)){
      SEED[c.key] = (c.value === true) ? 'true'
                  : (c.value === false) ? 'false'
                  : String(c.value);
    }
    c.value = saved(c.key, c.value);

    /* …and what the control is about to DRAW, for diagnostics' round-trip check: a switch
       shows its truthiness, a dropdown shows its text. */
    /* A key the host keeps private is reported as a count, never as its lines. M4.9 (bug 80):
       the page used to decide that for itself — every text box, whatever the host said — so
       when Grant chose to have "My filters" collected and the host's list went empty, the page
       still sent "0 lines (not recorded)", the host compared it with the real value, and the
       round-trip check flagged a mismatch on every visit. One list now, from the host. */
    var privateKeys = window.__aviaryPrivateKeys || [];
    RENDERED[c.key] = (c.type === 'toggle') ? (c.value ? 'true' : 'false')
                    : (privateKeys.indexOf(c.key) >= 0) ? lineCount(c.value) + ' lines (not recorded)'
                    : String(c.value);
  }

  if (c.type === 'select'){
    var opts = c.opts.map(function(o){
      return '<button class="sel__opt" data-v="' + o + '" aria-selected="' +
             (o === c.value ? 'true' : 'false') + '"><i>&#10003;</i>' + o + '</button>';
    }).join('');
    return badge +
      '<div class="sel" data-key="' + c.key + '"' + (pending ? ' data-disabled="true"' : '') + '>' +
        '<button class="sel__btn" aria-expanded="false"><span>' + c.value + '</span>' +
          '<svg viewBox="0 0 10 7" fill="none"><path d="M1 1l4 4 4-4" stroke="currentColor" ' +
          'stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg></button>' +
        '<div class="sel__pop" hidden>' + opts + '</div>' +
      '</div>';
  }
  if (c.type === 'toggle'){
    return badge + '<button class="sw" data-key="' + c.key + '" role="switch" aria-checked="' +
           (c.value ? 'true' : 'false') + '"' + (pending ? ' disabled' : '') + '></button>';
  }
  if (c.type === 'text'){
    /* The box is filled by script below, never by pasting the value into this markup. */
    return badge + '<div class="ta" data-key="' + c.key + '">' +
      '<textarea spellcheck="false" rows="7" aria-label="' + esc(row.t) + '"' + (pending ? ' disabled' : '') + '></textarea>' +
      '<div class="ta__bar"><span class="ta__said"></span>' +
      '<button class="btn" data-save="' + c.key + '"' + (pending ? ' disabled' : '') + '>Save</button></div>' +
      '<div class="mine"></div></div>';
  }
  if (c.type === 'button'){
    /* data-cmd, NOT data-key. A button is not a setting, and pretending it was is exactly
       how "Reset settings" ended up persisting a junk reset:true key and doing nothing. */
    return badge + '<button class="btn' + (c.danger ? ' btn--danger' : '') +
           '" data-cmd="' + c.cmd + '"' + (pending ? ' disabled' : '') + '>' + c.label + '</button>';
  }
  if (c.type === 'buttons'){
    return badge + '<div class="btns">' + c.items.map(function(b){
      return '<button class="btn' + (b.danger ? ' btn--danger' : '') + '" data-cmd="' + b.cmd + '"' +
             (pending ? ' disabled' : '') + '>' + b.label + '</button>';
    }).join('') + '</div>';
  }
  if (c.type === 'goto'){
    /* Moves to another pane of this page. NOT a command — nothing goes to the host, and the
       click handler takes it before the .btn branch that would post one. */
    return badge + '<button class="btn" data-goto="' + c.target + '"' +
           (pending ? ' disabled' : '') + '>' + c.label + '</button>';
  }
  return badge;
}

/* M6: the three Experimental badges, as small coloured labels (the plan's 🟢 🟡 🔵). */
var EXP_BADGE = {
  safe:    '<span class="xb xb--safe">Safe to try</span>',
  looks:   '<span class="xb xb--looks">Some sites may look wrong</span>',
  privacy: '<span class="xb xb--privacy">Privacy trade-off</span>'
};

function rowHtml(r){
  var key = r.ctl && r.ctl.key;
  /* M6: the note under an engine switch carries the way to act on it. */
  var note = (r.restart && key)
    ? '<span class="note" data-restart="' + key + '" hidden>Restart Aviary to apply this change. ' +
      '<button class="btn btn--note" data-cmd="restart">Restart Aviary</button></span>'
    : '';
  var title = r.exp ? '<b class="xt">' + r.t + (EXP_BADGE[r.exp] || '') + '</b>' : '<b>' + r.t + '</b>';
  var might = r.might ? '<span class="might"><b>What might happen:</b> ' + r.might + '</span>' : '';
  return '<div class="row"><div class="row__t">' + title +
         (r.d ? '<span>' + r.d + '</span>' : '') + might + note + (r.more ? (MORE[r.more] || '') : '') +
         '</div>' + control(r) + '</div>';
}

/* Beta Prep 2: a row's group:'…' starts a named group and the rows after it stay in it until the
   next one that names a group. A pane whose rows name none is one plain card, as before. */
function groupedRows(rows){
  var groups = [], last = null;
  rows.forEach(function(r){
    var name = r.group || (last ? last.name : '');
    if (!last || last.name !== name) { last = {name:name, rows:[]}; groups.push(last); }
    last.rows.push(r);
  });
  return groups.map(function(g){
    return (g.name ? '<h2 class="upd-h">' + g.name + '</h2>' : '') +
           '<div class="group">' + g.rows.map(rowHtml).join('') + '</div>';
  }).join('');
}

/* ── The Quik pane (M7 "Super Quik") ────────────────────────────────────── */
var BOLT = '<svg class="hero__mark" viewBox="0 0 24 24" fill="none" aria-hidden="true">' +
  '<path d="M13.8 2.6 5.1 13.4h6.3l-1.2 8L18.9 10.6h-6.3l1.2-8Z" stroke="var(--accent)" stroke-width="1.1" stroke-linejoin="round"/></svg>';
/* What Quik does — ONLY what is built and measured, stage by stage (HANDOFF §28). Nothing promised. */
var QUIK_DOES = [
  {t:'Measured where it was built, on 20 October', d:'On the development PC in Classic, startup took a median <b>735 ms</b> with Quik and <b>973 ms</b> without it — <b>24.4% faster</b>, across ten launches each on the same warmed profile. Twenty prepared new-tab opens took a median <b>8.3 ms</b>. Your own computer’s figures are at the top of this page; websites still need time to load.'},
  {t:'The engine gets a head start', d:'Quik starts the browser engine while the first window is being built and sends the tab’s setup requests together.'},
  {t:'A new tab kept ready', d:'The next Start Page is prepared while you read. Opening a new tab can show it immediately, with one extra page kept in memory.'},
  {t:'Ready for pages Aviary opens, too', d:'New in Beta Prep 2: a favourite’s “Open in New Tab”, a search for words you selected and a Start Page tile opened in a new tab take the ready tab as well, and are sent straight to their address.'},
  {t:'Less work before the Start Page', d:'Website appearance scripts are registered after the Start Page loads. Network blocking and privacy protections remain active.'},
  {t:'Glass when you choose it', d:'In Classic, Quik waits to build the Prism 2 decorations until you switch to that look.'},
  {t:'Keep recent tabs awake', d:'Tabs you used recently — the last half hour, or as long as you choose below — can stay awake, so returning to them does not need a reload.'},
  {t:'A fourth animation speed', d:'<b>Quik</b> — about half the length of Quick, for the whole browser and its own pages. Choose it below.'}
];
/* Beta: what does not work yet, said plainly - each one measured (HANDOFF §28). */
var QUIK_ISSUES = [
  {t:'Changing looks with many tabs', d:'Switching between Classic and Prism 2 still rebuilds open Start Pages and tab decorations. With many tabs, it can briefly pause the window; Quik does not remove that cost yet.'},
  {t:'When the ready tabs run out', d:'Quik normally keeps <b>one</b> tab ready, or two with Quik Labs. Opening more before replacements finish uses the ordinary path. A fresh window also needs time to prepare its first ready tab.'},
  {t:'Links a website opens are not ready tabs', d:'A link you Ctrl+click or middle-click on a page, and a page that opens a tab by itself, are tabs the browser engine makes for that page. So is a new tab set to open with the page you are on. They are made the ordinary way.'}
];
function renderQuik(s){
  var main = s.rows.filter(function(r){ return r.hero; });
  var opts = s.rows.filter(function(r){ return !r.hero && !r.lab; });
  var labs = s.rows.filter(function(r){ return r.lab; });
  var h = '<div class="group hero">' + BOLT +
    '<div class="hero__kicker">' + (QUIK.on ? 'Running now' : 'Super Quik') + '</div>' +
    '<div class="hero__title"><h2>Quik</h2><span class="chip chip--pre">Beta</span></div>' +
    '<div class="hero__name">A quicker Aviary — and it gets quicker, update by update.</div>' +
    '<div style="height:12px"></div></div>' +
    '<div class="group">' + main.map(rowHtml).join('') + '</div>';
  /* Beta Prep 2 (QuikStats.cs): what Quik does on THIS computer - filled when the pane is shown. */
  h += '<h2 class="upd-h">On this computer</h2><div class="group" id="qstats">' +
       rowHtml({t:'Measuring…', d:'The figures arrive when this page is opened.'}) + '</div>';
  h += '<h2 class="upd-h">What Quik does</h2><div class="group">' + QUIK_DOES.map(rowHtml).join('') + '</div>';
  h += '<h2 class="upd-h">Quik’s settings</h2>' +
    (QUIK.on ? '' : '<p class="lede">These open up once Aviary is running Quik: switch it on above, then restart.</p>') +
    '<div class="group">' + opts.map(rowHtml).join('') + '</div>';
  h += '<h2 class="upd-h">Quik Labs</h2>' +
    '<p class="lede">Optional experiments for Quik, off until you choose them. If Aviary stops unexpectedly soon after a change, its next launch switches Quik and its experiments off. Turn All Off in Experimental also resets these experiments.</p>' +
    '<div class="group">' + labs.map(rowHtml).join('') + '</div>';
  h += '<h2 class="upd-h">Beta — what doesn’t work yet</h2><div class="group">' +
    (QUIK_ISSUES.length ? QUIK_ISSUES.map(rowHtml).join('')
      : rowHtml({t:'Nothing known yet', d:'Quik is new. Anything found slower or broken in Quik is listed here, plainly, as soon as it is known.'})) +
    '</div>';
  return h;
}

/* Beta Prep 2: Quik's figures for this computer, from the host (QuikStats.cs). Timings only, and
   every word is set as text. */
function quikStatsAsk(){ post({type:'command', name:'quikStats'}); }
window.__aviaryQuikStats = function(q){
  var box = document.getElementById('qstats');
  if (!box || !q) { return; }
  var time = function(ms){ return ms >= 1000 ? (ms / 1000).toFixed(2) + ' s' : (ms < 10 ? ms.toFixed(1) : Math.round(ms)) + ' ms'; };
  var rows = [];

  rows.push(['This launch', q.launchMs
    ? time(q.launchMs) + ' from Aviary starting to its first page on screen, ' + (q.on ? 'with Quik.' : 'without Quik.')
    : 'Not measured yet.']);

  if (q.lastOnMs && q.lastOffMs) {
    var gain = Math.round((1 - q.lastOnMs / q.lastOffMs) * 100);
    rows.push(['With Quik and without', 'Last launch with Quik: ' + time(q.lastOnMs) + ' (' + q.lastOnAt + '). Last launch without it: ' +
      time(q.lastOffMs) + ' (' + q.lastOffAt + '). ' +
      (gain > 0 ? 'Quik was ' + gain + '% quicker.' : gain < 0 ? 'Quik was ' + (-gain) + '% slower that time.' : 'No difference.') +
      ' One launch of each is a rough guide: what else the computer was doing counts too.']);
  } else {
    rows.push(['With Quik and without', (q.lastOnMs ? 'Last launch with Quik: ' + time(q.lastOnMs) + '. ' : q.lastOffMs ? 'Last launch without Quik: ' + time(q.lastOffMs) + '. ' : '') +
      'Aviary keeps the last launch time of each kind on this computer. Once it has started both ways, the two are set side by side here.']);
  }

  rows.push(['New tabs since Aviary opened', !q.tabs ? 'None opened yet.'
    : q.tabs + (q.tabs === 1 ? ' opened. ' : ' opened. ') +
      (q.readyTabs ? q.readyTabs + ' from a ready tab, half of them in under ' + time(q.readyMedianMs) + '. ' : '') +
      (q.madeTabs ? q.madeTabs + ' made on the spot, half of them in under ' + time(q.madeMedianMs) + '.' : '')]);

  if (q.on) {
    rows.push(['Ready right now', q.readyWaiting === 1 ? '1 tab is made and waiting in this window.'
      : q.readyWaiting + ' tabs are made and waiting in this window.']);
  }

  box.textContent = '';
  rows.forEach(function(r){
    var row = document.createElement('div'); row.className = 'row';
    var t = document.createElement('div'); t.className = 'row__t';
    var b = document.createElement('b'); b.textContent = r[0]; t.appendChild(b);
    var d = document.createElement('span'); d.textContent = r[1]; t.appendChild(d);
    row.appendChild(t); box.appendChild(row);
  });
};

/* M6: Experimental - the promise, one button that turns everything off, then the rows in their
   groups. The groups come from the rows themselves, in the order they first appear. */
function renderExperimental(s){
  var groups = [], by = {};
  s.rows.forEach(function(r){
    var g = r.group || 'Other';
    if (!by[g]) { by[g] = []; groups.push(g); }
    by[g].push(r);
  });
  var html = '<div class="group"><div class="row"><div class="row__t"><b>Turn every experiment off</b>' +
      '<span>Back to Aviary as it ships, in one go. Anything that only changes when Aviary starts says so, ' +
      'with a button to restart.</span></div>' +
      '<button class="btn" data-cmd="experimentsOff">Turn All Off</button></div>' +
    '<div class="row"><div class="row__t"><b>What the labels mean</b><span class="xlegend">' +
      EXP_BADGE.safe + ' Nothing should change except what it says. ' +
      EXP_BADGE.looks + ' A website may draw oddly while it is on.' +
      /* The third label, Privacy trade-off, joins this line with the first experiment that wears it,
         together with the ask-once it promises. Not before: a legend entry for a label nothing wears
         would describe a behaviour that does not exist yet. (Preload on hover was to be the first; it
         was cut in stage 2, measured - HANDOFF §27.) */
    '</span></div></div>' +
    '<div class="row"><div class="row__t"><b>If something goes wrong</b><span>If Aviary stops unexpectedly soon ' +
      'after you change an experiment, it starts next time with every experiment off, and asks whether to turn ' +
      'them back on. This works whether or not data collection is on.</span></div></div></div>';
  groups.forEach(function(g){
    html += '<h2 class="upd-h">' + g + '</h2><div class="group">' + by[g].map(rowHtml).join('') + '</div>';
  });
  return html;
}


/* ── The Updates pane ─────────────────────────────────────────────────────── */
var DOME = '<svg class="hero__mark" viewBox="0 0 24 24" fill="none" aria-hidden="true">' +
  '<path d="M3 20V12.6A9 9 0 0 1 21 12.6V20" stroke="var(--accent)" stroke-width="1.1" stroke-linecap="round"/>' +
  '<path d="M12 3.6V20M7.6 5.1V20M16.4 5.1V20M3 14.4h18" stroke="var(--accent)" stroke-width=".6" stroke-linecap="round"/>' +
  '<path d="M2.2 20h19.6" stroke="var(--accent)" stroke-width="1.1" stroke-linecap="round"/></svg>';
var TICK = '<svg viewBox="0 0 8 8" fill="none"><path d="M1.5 4.2 3.2 5.9 6.5 2.3" stroke="#fff" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>';
var CHEV = '<svg class="bld__chev" viewBox="0 0 10 7" fill="none"><path d="M1 1l4 4 4-4" stroke="currentColor" ' +
  'stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>';

function notesHtml(notes){
  return (notes || []).map(function(n){
    return '<h3' + (n.warn ? ' class="warn"' : '') + '>' + n.h + '</h3><ul>' +
           n.items.map(function(i){ return '<li>' + i + '</li>'; }).join('') + '</ul>';
  }).join('');
}

function buildHead(u, tag){
  return '<span class="bld__tile">' + esc(entryCode(u)) + '</span>' +
         '<span class="bld__t"><b>' + esc(entryName(u)) + '</b><span>' + u.name + '</span></span>' + tag;
}

function renderUpdates(s){
  var now = BUILD.phaseNumber | 0;
  var h = '';

  if (CURRENT){
    var ms = CURRENT.milestones || [];
    /* A Beta Prep is finished the moment it is installed, so all its items are done; BuildInfo's milestone count is the
       alpha's. Its items are "changes", each with a date and a plain account of what was done and what was fixed. */
    var done = CURRENT.prep ? ms.length : Math.max(0, Math.min(BUILD.milestonesDone | 0, ms.length));
    var unit = CURRENT.unit || 'milestones';
    var meta = ['Version ' + esc(BUILD.version)];
    if (BUILD.builtOn) { meta.push('Built ' + esc(BUILD.builtOn)); }
    if (BUILD.engine) { meta.push('Engine ' + esc(BUILD.engine)); }

    var heroTag = ms.length ? 'details' : 'div';
    var headTag = ms.length ? 'summary' : 'div';
    h += '<' + heroTag + ' class="group hero hero--build"' + (ms.length && BUILD.preRelease ? ' open' : '') + '>' + DOME +
      '<' + headTag + ' class="hero__build"' + (ms.length ? ' aria-label="' + esc(buildName()) + ' ' + esc(unit) + '"' : '') + '>' +
      '<span class="hero__kicker">You’re on</span>' +
      '<span class="hero__title"><b class="hero__build-title">' + esc(buildName()) + '</b>' +
        '<span class="chip chip--code">' + esc(buildCode()) + (ms.length ? CHEV : '') + '</span>' +
        (BUILD.preRelease ? '<span class="chip chip--pre">Pre-release</span>' : '<span class="chip chip--ok">Latest</span>') +
      '</span>' +
      '<span class="hero__name">' + CURRENT.name + '</span>' +
      '<span class="hero__meta">' + meta.join(' &middot; ') + '</span></' + headTag + '>';

    if (ms.length){
      h += '<div class="bar" style="grid-template-columns:repeat(' + ms.length + ',1fr)">' +
        ms.map(function(m, i){ return '<i style="--i:' + i + '" class="' + (i < done ? 'done' : (i === done ? 'next' : '')) + '"></i>'; }).join('') +
        '</div><div class="bar__label"><span><b>' + done + ' of ' + ms.length + '</b> ' + esc(unit) + ' done</span>' +
        (done < ms.length ? '<span>Next: ' + esc(ms[done].n || '') + ' · ' + ms[done].t + '</span>' : '') + '</div>' +
        '<ol class="ms" aria-label="Build ' + esc(unit) + '">' + ms.map(function(m, i){
          var st = i < done ? 'done' : (i === done ? 'next' : 'todo');
          return '<li class="' + st + '"><span class="ms__dot">' + TICK + '</span>' +
                 '<span class="ms__n">' + esc(m.n || ('M' + i)) + '</span>' +
                 '<span class="ms__t">' + m.t + (m.d ? '<small>' + m.d + '</small>' : '') + '</span>' +
                 '<span class="ms__w">' + (st === 'done' ? (m.when || '') : (st === 'next' ? 'Next' : '')) + '</span></li>';
        }).join('') + '</ol>';
    }
    h += '</' + heroTag + '>';
  }

  /* The pane's own rows go through the same renderer as every other pane's, so a gated row
     here is badged exactly like one anywhere else. */
  if (s.rows.length) { h += '<div class="group">' + s.rows.map(rowHtml).join('') + '</div>'; }

  if (CURRENT && CURRENT.notes){
    h += '<h2 class="upd-h">What’s new in ' + esc(buildName()) + (BUILD.preRelease ? ' so far' : '') + '</h2>';
    if (now === 5 && !CURRENT.prep) {
      h += '<div class="group hero"><div class="hero__kicker">M7 · Super Quik</div>' +
        '<div class="hero__title"><h2>Quik</h2><span class="chip chip--pre">Beta</span></div>' +
        '<p class="lede">An earlier start for the engine, a new tab prepared in advance, and a speed of its own.</p>' +
        '<button class="btn" data-goto="quik">Set up Quik</button></div>';
    }
    h += '<div class="group notes">' + notesHtml(CURRENT.notes) + '</div>';
  }

  var next = UPDATES.filter(function(u){ return u.phase > now; });
  if (next.length){
    h += '<h2 class="upd-h">Coming next</h2>' + next.map(function(u){
      return '<div class="group bld bld--todo"><div class="bld__head">' + buildHead(u, '<span class="chip">Planned</span>') + '</div>' +
             '<div class="bld__body"><p>' + u.summary + '</p>' +
             (u.bits ? '<div class="bits">' + u.bits.map(function(b){ return '<span>' + b + '</span>'; }).join('') + '</div>' : '') +
             '</div></div>';
    }).join('');
  }

  /* Earlier builds: every entry before the one you are on — an earlier phase, or the same phase with a lower prep
     (Alpha Build 5 is phase 5 with no prep, so a Beta Prep 1 on top of it shows it here, newest first). */
  var past = UPDATES.filter(function(u){
    return u.phase < now || (u.phase === now && (u.prep | 0) < (BUILD.prepNumber | 0));
  }).reverse();
  if (past.length){
    h += '<h2 class="upd-h">Earlier builds</h2>' + past.map(function(u){
      return '<details class="group bld"><summary class="bld__head">' +
             buildHead(u, '<span class="bld__when">' + (u.when || '') + '</span>' + CHEV) + '</summary>' +
             '<div class="bld__body"><p>' + u.summary + '</p><div class="notes">' + notesHtml(u.notes) + '</div></div></details>';
    }).join('');
  }

  return h + '<p class="lede upd-foot">' + PROLOGUE + '</p>';
}

/* A row's expandable detail. The body is filled by script from injected data, never pasted
   into this markup — see the diagnostics list below. */
var MORE = {
  diag: '<details class="more"><summary>Show all sixteen categories and masking limits</summary>' +
        '<div class="more__body" id="diaglist"></div></details>',
  /* Filled by the host when "Show" is pressed — site names are website-controlled, so every
     one goes in through textContent. */
  sitedata: '<div class="sitedata" id="sitedata" hidden></div>',
  /* Shields: the lists and whose they are (filled from LISTS below), and the sites with
     Shields down (filled by the host on "Show", through textContent). */
  lists: '<details class="more"><summary>What the lists are, and whose they are</summary>' +
         '<div class="more__body" id="listsbox"></div></details>',
  shieldsites: '<div class="sitedata" id="shieldsites" hidden></div>',
  encsites: '<div class="sitedata" id="encsites" hidden></div>',
  enclists: '<details class="more"><summary>Where it comes from</summary><div class="more__body" id="encbox"></div></details>',
  /* Every shortcut, from the one table the browser itself reads (M4.5). */
  keys: '<details class="more"><summary>Show every shortcut</summary>' +
        '<div class="more__body"><div class="keys" id="keylist"></div></div></details>',
  /* Shields' own figures (M4.5): the line is always there, the breakdown opens. */
  shieldstats: '<details class="more"><summary>The last seven days, and what was stopped most</summary>' +
               '<div class="more__body"><div class="shx" id="shstats"></div></div></details>'
};

var nav = document.getElementById('nav');
var main = document.getElementById('main');

SECTIONS.forEach(function(s, i){
  /* Beta Prep 2: a pane with a parent (Legal's two documents) is reached from its parent's page and
     has no button of its own in the side menu; showPane lights its parent's instead. */
  if (!s.parent) {
    if (s.id === 'autofill' || s.id === 'updates') nav.appendChild(document.createElement('hr'));
    var b = document.createElement('button');
    b.innerHTML = ICON[s.icon] + '<span>' + s.name + '</span>';
    b.setAttribute('data-target', s.id);
    if (i === 0) b.setAttribute('aria-current','true');
    nav.appendChild(b);
  }

  var pane = document.createElement('section');
  pane.className = 'pane' + (i === 0 ? ' on' : '');
  pane.id = 'pane-' + s.id;
  if (s.parent) { pane.setAttribute('data-parent', s.parent); }

  var body = '<h1>' + s.title + '</h1><p class="lede">' + s.lede + '</p>';
  if (s.about){
    /* Filled from BUILD by textContent below — the engine string comes from WebView2. */
    body += '<div class="group"><div class="row"><div class="about">' +
      '<div><dt>Version</dt><dd id="ab-version"></dd></div>' +
      '<div><dt>Release</dt><dd id="ab-release"></dd></div>' +
      '<div><dt>Engine</dt><dd id="ab-engine"></dd></div>' +
      '<div><dt>Built</dt><dd id="ab-built"></dd></div>' +
      '<div><dt>Interface</dt><dd>WinUI 3 &middot; Windows App SDK &middot; .NET 9</dd></div>' +
      '<div><dt>Identifies as</dt><dd><code id="ua"></code></dd></div>' +
      '</div></div></div>' +
      '<p class="lede">Aviary is an independent project made by Grant at Wally Studios. It is not affiliated with Apple, and it is not ' +
      'Safari &mdash; Apple owns that mark. Windows, WinUI and WebView2 are Microsoft&rsquo;s.</p>' +
      '<div class="btns"><button class="btn" data-goto="terms">Terms of Use</button>' +
      '<button class="btn" data-goto="privacyPolicy">Privacy Policy</button>' +
      '<button class="btn" data-goto="copyright">Copyright notice</button></div>';
  } else if (s.policy){
    body += '<article class="group" id="privacy-policy-copy" style="padding:24px;max-width:780px;user-select:text"></article>';
  } else if (s.doc){
    /* Beta Prep 2: the Terms of Use and the Copyright notice, drawn as plain text below. */
    body += '<p><button class="btn" data-goto="legal">&larr; Legal</button></p>' +
            '<article class="group" id="legal-' + s.doc + '-copy" style="padding:24px;max-width:780px;user-select:text"></article>';
  } else if (s.safety){
    /* Beta Prep 2: a score ring, the findings in four groups, and one button that fixes everything fixable. */
    body += '<div class="group sc-card"><div class="sc-ring" id="sc-ring"><b id="sc-score">–</b></div>' +
            '<div class="sc-card__t"><b id="sc-sum">Checking…</b><span id="sc-sub"></span></div>' +
            '<div class="btns"><button class="btn" id="sc-fixall" hidden>Fix everything</button>' +
            '<button class="btn" id="sc-again">Check again</button></div></div>' +
            '<div id="sc-list"></div>';
  } else if (s.storage){
    body += renderStorage();
  } else if (s.perf){
    body += renderPerf();
    /* M4.6: the Performance pane has a row of its own now - how often it measures. */
    if (s.rows.length) { body += '<div class="group">' + s.rows.map(rowHtml).join('') + '</div>'; }
  } else if (s.updates){
    body += renderUpdates(s);
  } else if (s.quik){
    body += renderQuik(s);
  } else if (s.experimental){
    body += renderExperimental(s);
  } else {
    body += groupedRows(s.rows);
  }
  pane.innerHTML = body;
  main.appendChild(pane);
});

/* Plain text from the same source as PRIVACY.md. No remote policy, HTML injection or tracking.
   Beta Prep 2: the Terms of Use and the Copyright notice are drawn the same way, from LegalTexts.cs. */
function drawLegalDoc(box, doc){
  if (!box || !doc) { return; }
  var revision = document.createElement('p');
  revision.textContent = 'Revision: ' + doc.revision;
  box.appendChild(revision);
  var summary = document.createElement('p');
  summary.textContent = doc.summary;
  box.appendChild(summary);
  (doc.sections || []).forEach(function(section){
    var h = document.createElement('h2'); h.textContent = section.title; box.appendChild(h);
    (section.paragraphs || []).forEach(function(paragraph){
      var p = document.createElement('p'); p.textContent = paragraph; box.appendChild(p);
    });
  });
}
var policy = window.__aviaryPrivacyPolicy;
drawLegalDoc(document.getElementById('privacy-policy-copy'), policy);
var LEGAL = (typeof window.__aviaryLegal === 'object' && window.__aviaryLegal) || {};
drawLegalDoc(document.getElementById('legal-terms-copy'), LEGAL.terms);
drawLegalDoc(document.getElementById('legal-copyright-copy'), LEGAL.copyright);
(function(){
  function put(id, text){ var el = document.getElementById(id); if (el) { el.textContent = text || ''; } }
  put('lg-terms-rev', LEGAL.terms && LEGAL.terms.revision);
  put('lg-copy-rev', LEGAL.copyright && LEGAL.copyright.revision);
  put('lg-policy-rev', policy && policy.revision);
  put('lg-agreed', LEGAL.agreedRevision
    ? 'You agreed to the Terms of Use (revision ' + LEGAL.agreedRevision + ')' + (LEGAL.agreedOn ? ' on ' + LEGAL.agreedOn : '') +
      '. Aviary keeps that in its settings on this computer and sends it nowhere. If the Terms change, Aviary asks again.'
    : 'This test copy was started without the “I agree” screen, so no agreement is recorded.');
})();

/* Website data, from the host: [{site, cookies, bytes}]. */
function sizeText(b){
  if (typeof b !== 'number' || !isFinite(b) || b < 0) { return '—'; }
  var u = ['B','KB','MB','GB','TB'], i = 0;
  while (b >= 1000 && i < u.length - 1) { b /= 1000; i++; }
  if (i && Number(b.toFixed(b < 10 ? 2 : 1)) >= 1000 && i < u.length - 1) { b /= 1000; i++; }
  return (i === 0 ? String(Math.round(b)) : b.toFixed(b < 10 ? 2 : 1)) + ' ' + u[i];
}
window.__aviarySiteData = function(list){
  var box = document.getElementById('sitedata');
  if (!box) { return; }
  box.hidden = false;
  box.textContent = '';
  if (!list || !list.length){
    var none = document.createElement('div');
    none.className = 'sd__empty';
    none.textContent = 'No site has kept anything in this profile.';
    box.appendChild(none);
    return;
  }
  list.forEach(function(s){
    var row = document.createElement('div');
    row.className = 'sd';
    var name = document.createElement('b');
    name.textContent = s.site;
    var what = document.createElement('i');
    var parts = [];
    if (s.cookies) { parts.push(s.cookies + (s.cookies === 1 ? ' cookie' : ' cookies')); }
    if (s.bytes) { parts.push(sizeText(s.bytes) + ' stored'); }
    what.textContent = parts.join(' \u00b7 ');
    var remove = document.createElement('button');
    remove.textContent = 'Remove';
    remove.setAttribute('data-site', s.site);
    row.appendChild(name); row.appendChild(what); row.appendChild(remove);
    box.appendChild(row);
  });
};

/* M7: one setting can have two dropdowns - Animation speed in Appearance and in Quik. Every one of them shows
   the value, even one it does not offer (Appearance never offers Quik: its button just says so). */
function syncSelects(key, value, except){
  var k = (window.CSS && CSS.escape) ? CSS.escape(key) : key;
  document.querySelectorAll('.sel[data-key="' + k + '"]').forEach(function(sel){
    if (sel === except) { return; }
    sel.querySelectorAll('.sel__opt').forEach(function(o){
      o.setAttribute('aria-selected', o.getAttribute('data-v') === String(value) ? 'true' : 'false');
    });
    sel.querySelector('.sel__btn span').textContent = String(value);
  });
  if (key === 'animationSpeed') { quikSpeedNote(); }
}
function quikSpeedNote(){
  var n = document.getElementById('quikspeed'), b = document.querySelector('#pane-look .sel[data-key=animationSpeed] .sel__btn span');
  if (!n || !b) { return; }
  n.hidden = b.textContent !== 'Quik';
  n.textContent = ' Quik is chosen in Settings → Quik' + (QUIK.on ? '.' : ' — until Aviary is running Quik, it moves as Quick.');
}

/* Shows the restart note while a launch-time switch - or choice - differs from what the engine started with. */
function restartNote(key, value){
  var n = document.querySelector('.note[data-restart="' + key + '"]');
  if (!n) { return; }
  if (key in LAUNCH) { n.hidden = (LAUNCH[key] === value); }
  else if (key in LAUNCH_TEXT) { n.hidden = (LAUNCH_TEXT[key] === String(value)); }
}
Object.keys(LAUNCH).forEach(function(k){ restartNote(k, saved(k, LAUNCH[k]) === true); });
Object.keys(LAUNCH_TEXT).forEach(function(k){ restartNote(k, saved(k, LAUNCH_TEXT[k])); });
quikSpeedNote();

var uaEl = document.getElementById('ua');
if (uaEl) uaEl.textContent = navigator.userAgent;

function fillText(id, text){ var el = document.getElementById(id); if (el) { el.textContent = text; } }
fillText('ab-version', BUILD.version + ' · ' + buildName() + ' (' + buildCode() + ')');
fillText('ab-release', BUILD.preRelease ? 'Pre-release · ' + (BUILD.progress || '') : 'Released');
fillText('ab-engine', 'WebView2 ' + (BUILD.engine ? BUILD.engine + ' ' : '') + '(Chromium, via Microsoft Edge)');
fillText('ab-built', BUILD.builtOn || '—');

/* textContent, not innerHTML: a folder name is user data and can contain anything. */
var dlPath = document.getElementById('dlpath');
if (dlPath) dlPath.textContent = PATHS.downloads || '';
/* M5: the host says where downloads go after "Change…" - as text, like the line above. */
window.__aviaryDownloadDir = function(p){ var el = document.getElementById('dlpath'); if (el) { el.textContent = p || ''; } };

/* The collection row: its live status and folder, and the full list of what is collected —
   built from the same C# list as manifest.json and summary.md, so the three cannot drift. */
function diagStatus(d){
  var s = document.getElementById('diagstatus');
  if (s) s.textContent = (d && d.status) || '';
  var p = document.getElementById('diagpath');
  if (p) p.textContent = (d && d.folder) || '';
}
diagStatus(DIAG);

/* Host to page, one-way: the switch has moved itself; the words under it follow. */
window.__aviaryDiagStatus = function(d){ if (d) { DIAG = d; } diagStatus(DIAG); };

/* ── Shields: the lists' line, their detail, and the sites with Shields down ── */
function num(n){ return (n | 0).toLocaleString('en-US'); }
function listsLine(d){
  var el = document.getElementById('listsline');
  var btn = document.querySelector('.btn[data-cmd="listsUpdate"]');
  if (btn) { btn.disabled = !!(d && d.updating); btn.textContent = (d && d.updating) ? 'Checking…' : 'Update now'; }
  var back = document.querySelector('.btn[data-cmd="filtersRestore"]');
  if (back) { back.disabled = !!(d && d.updating); }
  if (!el) { return; }
  if (!d || !d.lists) { el.textContent = ''; return; }
  if (d.updating) { el.textContent = 'Checking for newer lists…'; return; }
  var checked = d.checkedAt ? 'Last checked ' + d.checkedAt + (d.result ? ' — ' + d.result : '')
                            : (d.result ? d.result + ' ' : '') + 'Never checked for newer ones.';
  /* "My filters" is written here, not downloaded: it is not one of the lists this line is about. */
  var lists = d.lists.filter(function(l){ return l.setting !== 'customFilters'; });
  var on = lists.filter(function(l){ return l.on !== false; });
  if (!on.length) {
    el.textContent = 'Every list is switched off, so only Aviary’s own short list of trackers is blocking, ' +
                     'and nothing is hidden. ' + checked;
    return;
  }
  var have = on.map(function(l){
    return l.name + (l.modified ? ' of ' + l.modified : l.source === 'missing' ? ' (missing)' : '');
  }).join(', ');
  var off = lists.length - on.length;
  el.textContent = (d.ready ? 'Using ' : 'Loading ') + have + '. ' +
    (off ? off + (off === 1 ? ' other list is' : ' others are') + ' switched off. ' : '') + checked;
}
function listsBox(d){
  var box = document.getElementById('listsbox');
  if (!box || !d || !d.lists) { return; }
  box.textContent = '';
  var ul = document.createElement('ul');
  d.lists.forEach(function(l){
    var li = document.createElement('li');
    var b = document.createElement('b');
    b.textContent = l.name;
    li.appendChild(b);

    /* What this list is, then what it brought and where it came from (M4.5). Everything here
       is text: a list is a file from someone else, and its name is not markup. */
    /* "My filters" counts differently: what matters is how many of the lines Aviary can use. */
    var about = l.setting === 'customFilters'
      ? [num(Math.max(0, l.rules - ((d.mine || []).length))) + ' in use',
         (d.mine || []).length ? (d.mine.length + ' ' + (d.mine.length === 1 ? 'line' : 'lines') + ' Aviary cannot use') : '']
      : l.on === false
      ? ['switched off']
      : [l.version ? 'version ' + l.version : '',
         l.source,
         l.rules ? num(l.rules) + ' rules read' : (l.lines ? num(l.lines) + ' lines' : ''),
         l.skipped ? num(l.skipped) + ' skipped' : ''];
    about = about.filter(function(s){ return s; }).join(', ');
    li.appendChild(document.createTextNode(' — ' + String(l.what || '').toLowerCase() + '. ' +
      about.charAt(0).toUpperCase() + about.slice(1) + '.'));

    if (l.on !== false && l.by && l.licence){
      var small = document.createElement('small');
      small.textContent = 'By ' + l.by + ', used exactly as published, under the ' + l.licence + ' licence.';
      li.appendChild(small);
    }
    ul.appendChild(li);
  });
  box.appendChild(ul);

  if (d.ready) {
    var counts = document.createElement('p');
    counts.textContent = 'Aviary reads ' + num(d.network) + ' blocking rules and ' + num(d.cosmetic) +
      ' rules that hide what ads leave behind. ' + num(d.skipped) + ' more are kinds it does not use.';
    box.appendChild(counts);

    if (d.skippedBy && d.skippedBy.length){
      var why = document.createElement('p');
      why.textContent = 'What it skips, most first: ' + d.skippedBy.map(function(x){
        return x.why + ' (' + num(x.count) + ')';
      }).join(', ') + '.';
      box.appendChild(why);
    }
  }

  var credit = document.createElement('p');
  credit.textContent = 'The lists are other people’s work, bundled unchanged and credited above. ' +
    'Aviary adds a short list of its own, kept separately. "Use the shipped lists" deletes the copies ' +
    'downloaded since and goes back to the ones Aviary was built with.';
  box.appendChild(credit);
}
listsLine(LISTS);
listsBox(LISTS);
mineBox(LISTS);
window.__aviaryListsStatus = function(d){ if (d) { LISTS = d; } listsLine(LISTS); listsBox(LISTS); mineBox(LISTS); };

/* Each site with a setting of its own, and the three ways to change it (M4.5). Site names
   come from browsing, so every one of them goes in as text. */
window.__aviaryShieldsSites = function(d){
  var box = document.getElementById('shieldsites');
  if (!box) { return; }
  var sites = (d && d.sites) || [];
  var fallback = (d && d.fallback) || 'Standard';
  box.hidden = false;
  box.textContent = '';

  var forget = document.querySelector('.btn[data-cmd="shieldsSitesReset"]');
  if (forget) { forget.disabled = !sites.length; }

  if (!sites.length){
    var none = document.createElement('div');
    none.className = 'sd__empty';
    none.textContent = 'Every site follows the setting above (' + fallback + ').';
    box.appendChild(none);
    return;
  }

  sites.forEach(function(s){
    var row = document.createElement('div');
    row.className = 'sd';

    var name = document.createElement('b');
    name.textContent = s.site;
    row.appendChild(name);

    var seg = document.createElement('div');
    seg.className = 'segsm';
    ['Off','Standard','Strict'].forEach(function(mode){
      var b = document.createElement('button');
      b.textContent = mode;
      b.setAttribute('aria-pressed', s.mode === mode ? 'true' : 'false');
      b.setAttribute('data-site-mode', s.site + '|' + mode);
      b.setAttribute('aria-label', mode + ' for ' + s.site);
      seg.appendChild(b);
    });
    row.appendChild(seg);

    var undo = document.createElement('button');
    undo.textContent = 'Use the default';
    undo.setAttribute('data-site-reset', s.site);
    row.appendChild(undo);

    box.appendChild(row);
  });
};

/* ── What Shields stopped: this session, 7 days, all time (M4.5) ──────────── */
function shieldStats(d){
  var line = document.getElementById('shline');
  if (line){
    line.textContent = num(d.session) + ' since Aviary started · ' + num(d.week) + ' in the last 7 days · ' +
      num(d.all) + ' all time' + (d.since ? ', since ' + d.since : '') + '.';
  }

  var box = document.getElementById('shstats');
  if (!box) { return; }
  box.textContent = '';

  var figures = document.createElement('div');
  figures.className = 'shx__n';
  [['This session', num(d.session), 'requests stopped'],
   ['Last 7 days', num(d.week), stSize(d.weekBytes) + ' not downloaded'],
   ['All time', num(d.all), stSize(d.allBytes) + ' not downloaded'],
   ['Time saved', Math.round(d.allSeconds) + 's', 'at about 30 ms each']].forEach(function(f){
    var cell = document.createElement('div');
    var b = document.createElement('b');
    b.textContent = f[1];
    var top = document.createElement('span');
    top.textContent = f[0];
    var sub = document.createElement('span');
    sub.textContent = f[2];
    cell.appendChild(b); cell.appendChild(top); cell.appendChild(sub);
    figures.appendChild(cell);
  });
  box.appendChild(figures);

  var days = (d.days || []).slice(-7);
  if (days.length === 7){
    var most = Math.max.apply(null, days.concat([1]));
    var bars = document.createElement('div');
    bars.className = 'shx__days';
    days.forEach(function(n){
      var i = document.createElement('i');
      i.style.height = Math.max(2, Math.round(n / most * 100)) + '%';
      if (!n) { i.style.opacity = '.22'; }
      i.title = num(n) + ' blocked';
      bars.appendChild(i);
    });
    var labels = document.createElement('div');
    labels.className = 'shx__lab';
    var names = ['Sun','Mon','Tue','Wed','Thu','Fri','Sat'];
    var today = new Date().getDay();
    for (var k = 6; k >= 0; k--){
      var lab = document.createElement('span');
      lab.textContent = k === 0 ? 'Today' : names[(today - k + 7) % 7];
      labels.appendChild(lab);
    }
    box.appendChild(bars);
    box.appendChild(labels);
  }

  var two = document.createElement('div');
  two.className = 'shx__two';
  [['Stopped most often', d.trackers, 'Nothing has been stopped yet.'],
   ['On these sites', d.sites, 'No site has needed Shields yet.']].forEach(function(pair){
    var col = document.createElement('div');
    var h = document.createElement('h4');
    h.textContent = pair[0];
    col.appendChild(h);
    var rows = pair[1] || [];
    if (!rows.length){
      var none = document.createElement('div');
      none.className = 'shx__none';
      none.textContent = pair[2];
      col.appendChild(none);
    } else {
      var ol = document.createElement('ol');
      rows.forEach(function(r){
        var li = document.createElement('li');
        var s = document.createElement('span');
        s.textContent = r.name;
        var i = document.createElement('i');
        i.textContent = num(r.count);
        li.appendChild(s); li.appendChild(i);
        ol.appendChild(li);
      });
      col.appendChild(ol);
    }
    two.appendChild(col);
  });
  box.appendChild(two);

  var foot = document.createElement('p');
  foot.className = 'shx__none';
  foot.textContent = 'These are the Privacy Report’s own counts, kept on this computer. Private windows were ' +
    'never counted into them. "Start again" puts every figure here back to zero.';
  box.appendChild(foot);
}
window.__aviaryShieldStats = function(d){ if (d) { shieldStats(d); } };

/* ── My filters: the box, what it saved, and the lines it could not use ───── */
function mineBox(d){
  var wrap = document.querySelector('.ta[data-key="customFilters"]');
  if (!wrap) { return; }
  var said = wrap.querySelector('.ta__said');
  var box = wrap.querySelector('.mine');
  var problems = (d && d.mine) || [];
  var mine = ((d && d.lists) || []).filter(function(l){ return l.setting === 'customFilters'; })[0];

  if (said){
    var using_ = mine ? Math.max(0, mine.rules - problems.length) : 0;
    said.textContent = !mine ? 'No rules of your own yet.'
      : num(using_) + (using_ === 1 ? ' rule in use' : ' rules in use') +
        (problems.length ? ' · ' + problems.length + (problems.length === 1 ? ' line Aviary cannot use' : ' lines Aviary cannot use') : '');
  }

  if (!box) { return; }
  box.textContent = '';
  problems.forEach(function(p){
    var line = document.createElement('div');
    var b = document.createElement('b');
    b.textContent = 'Line ' + p.line + ': ' + (p.text.length > 60 ? p.text.slice(0, 59) + '…' : p.text);
    line.appendChild(b);
    line.appendChild(document.createTextNode(' — ' + p.why + '.'));
    box.appendChild(line);
  });
}

/* The boxes are filled from the saved value directly: what a person typed is their text,
   never markup, and never a boolean the way saved() would read "true". */
document.querySelectorAll('.ta').forEach(function(wrap){
  var key = wrap.getAttribute('data-key');
  var ta = wrap.querySelector('textarea');
  if (ta) { ta.value = (key in SAVED) ? String(SAVED[key]) : ''; }
});

/* ── The Shields pane asks for its own figures when it comes on screen ────── */
function shieldsWatch(){
  var pane = document.getElementById('pane-shields');
  if (!pane || !pane.classList.contains('on')) { return; }
  post({type:'command', name:'shieldsStats'});
  post({type:'command', name:'shieldsSites'});
}
nav.addEventListener('click', function(){ setTimeout(shieldsWatch, 0); });
setTimeout(shieldsWatch, 0);

/* ── Wally Secure Enclave (Beta Prep 3): the same, for its own page ────────── */
function enclaveWatch(){
  var pane = document.getElementById('pane-enclave');
  if (pane && pane.classList.contains('on')) { post({type:'command', name:'enclaveStatus'}); }
}
nav.addEventListener('click', function(){ setTimeout(enclaveWatch, 0); });
setTimeout(enclaveWatch, 0);

/* List names come from files and site names from browsing: every one of them goes in as text. */
window.__aviaryEnclave = function(d){
  function say(id, text){ var el = document.getElementById(id); if (el) { el.textContent = text; } }
  function some(n, one, many){ return num(n) + ' ' + (n === 1 ? one : many); }
  ['enclaveBackground','enclaveDownloads','enclaveCopies'].forEach(function(key){
    var sw = document.querySelector('.sw[data-key="' + key + '"]');
    if (sw) { sw.style.opacity = d.on ? '' : '.45'; }
  });

  var c = d.counts, did = [];
  if (c.site) { did.push(some(c.site, 'site', 'sites')); }
  if (c.background) { did.push(some(c.background, 'background request', 'background requests')); }
  if (c.download) { did.push(some(c.download, 'download held back', 'downloads held back')); }
  if (c.link) { did.push(some(c.link, 'link', 'links')); }
  if (c.copy) { did.push(some(c.copy, 'copied command', 'copied commands')); }
  say('enccounts', (did.length ? did.join(', ') : 'Nothing yet') + '. This is not saved: it starts again each time Aviary does.');

  var lists = d.lists || [], known = 0;
  lists.forEach(function(l){ if (l.harmful) { known += l.sites; } });
  say('enclists', !d.on ? 'Not read while the main switch is off.'
    : known ? some(known, 'site', 'sites') + ' reported for phishing. The list came with this version of Aviary, and a newer version brings a newer one.'
    : 'The list could not be read, so only the other checks are working: names that look like a known one, disguised downloads, copied commands and pages reaching into your home.');
  var box = document.getElementById('encbox');
  if (box) {
    box.textContent = '';
    if (!lists.length) { box.textContent = 'None at the moment.'; }
    var ul = document.createElement('ul');
    lists.forEach(function(l){
      var li = document.createElement('li'), b = document.createElement('b'), small = document.createElement('small');
      b.textContent = l.name; li.appendChild(b);
      li.appendChild(document.createTextNode(' — ' + some(l.sites, l.harmful ? 'site' : 'popular site', l.harmful ? 'sites' : 'popular sites') + ', from ' + l.date + '.' + (l.harmful ? '' : ' It stops nothing: it keeps one bad page from blocking a whole well-known site.')));
      small.textContent = l.credit; li.appendChild(small);
      ul.appendChild(li);
    });
    if (lists.length) { box.appendChild(ul); }
  }

  var sites = document.getElementById('encsites'), all = document.querySelector('.btn[data-cmd="enclaveStopAllowingAll"]');
  if (all) { all.disabled = !d.allowed.length; }
  if (!sites) { return; }
  sites.hidden = false;
  sites.textContent = '';
  if (!d.allowed.length) {
    var none = document.createElement('div');
    none.className = 'sd__empty'; none.textContent = 'None. Every site is checked.';
    sites.appendChild(none);
  }
  d.allowed.forEach(function(site){
    var row = document.createElement('div'), name = document.createElement('b'), undo = document.createElement('button');
    row.className = 'sd';
    name.textContent = site;
    undo.textContent = 'Check it again';
    undo.setAttribute('aria-label', 'Check ' + site + ' again');
    undo.setAttribute('data-enclave-site', site);
    row.appendChild(name); row.appendChild(undo);
    sites.appendChild(row);
  });
};

/* ── Every keyboard shortcut (M4.5) ──────────────────────────────────── */
/* The same list the browser itself acts on: MainWindow's accelerators and the page-side MAP in
   BrowserTab.cs, which is why a shortcut works on a website too. Kept in this order on purpose -
   tabs, then the page, then windows - rather than alphabetically. */
var KEYS = [
  {h:'Tabs and windows', rows:[
    ['Ctrl T', 'New tab'],
    ['Ctrl W', 'Close this tab'],
    ['Ctrl Tab', 'Next tab'],
    ['Ctrl Shift Tab', 'Previous tab'],
    ['Ctrl 1 – 8', 'Go to that tab'],
    ['Ctrl 9', 'Go to the last tab'],
    ['Ctrl Shift N', 'New private window'],
    ['Ctrl Shift A', 'Search your open tabs']
  ]},
  {h:'Getting about', rows:[
    ['Ctrl L', 'Type an address or search'],
    ['Ctrl R', 'Reload — or stop, while a page is loading'],
    ['Ctrl Shift R', 'Reader'],
    ['Ctrl F', 'Find on this page'],
    ['Esc', 'Close the find bar'],
    ['F11', 'Full screen']
  ]},
  /* M5 stage 3 - clicks, not keys, but this is where anyone looks for them. */
  {h:'Links', rows:[
    ['Ctrl click', 'Open in a new tab, behind this one'],
    ['Middle click', 'Open in a new tab, behind this one'],
    ['Ctrl Shift click', 'Open in a new tab, in front'],
    ['Shift click', 'Open in a new window'],
    ['Alt click', 'Download the linked file']
  ]},
  {h:'Keeping things', rows:[
    ['Ctrl D', 'Add to Favourites'],
    ['Ctrl Shift D', 'Add to Reading List'],
    ['Ctrl H', 'History'],
    ['Ctrl J', 'Downloads'],
    ['Ctrl Alt L', 'Downloads, as in Safari'],
    ['Ctrl Shift L', 'Show or hide the sidebar']
  ]},
  {h:'Size', rows:[
    ['Ctrl +', 'Zoom in'],
    ['Ctrl -', 'Zoom out'],
    ['Ctrl 0', 'Back to 100%']
  ]},
  {h:'Settings', rows:[
    ['Ctrl ,', 'Open Settings']
  ]}
];

function keyList(){
  var box = document.getElementById('keylist');
  if (!box) { return; }
  box.textContent = '';
  KEYS.forEach(function(group){
    var section = document.createElement('div');
    var h = document.createElement('h4');
    h.textContent = group.h;
    section.appendChild(h);
    var dl = document.createElement('dl');
    group.rows.forEach(function(row){
      var dt = document.createElement('dt');
      row[0].split(' ').forEach(function(key, i){
        if (i) { dt.appendChild(document.createTextNode(' ')); }
        var k = document.createElement('kbd');
        k.textContent = key;
        dt.appendChild(k);
      });
      var dd = document.createElement('dd');
      dd.textContent = row[1];
      dl.appendChild(dt);
      dl.appendChild(dd);
    });
    section.appendChild(dl);
    box.appendChild(section);
  });
}
keyList();

/* ── Search: the suggestions row names the engine it would send to (M4) ── */
function engineNamed(name){
  for (var i = 0; i < ENGINES.length; i++) { if (ENGINES[i].name === name) { return ENGINES[i]; } }
  return ENGINES[0];
}
function suggestRow(){
  var sel = document.querySelector('.sel[data-key="searchEngine"] .sel__btn span');
  var engine = engineNamed(sel ? sel.textContent : saved('searchEngine', ENGINES[0].name));
  var sw = document.querySelector('.sw[data-key="suggest"]');
  var el = document.getElementById('sgtext');
  var own = 'Aviary’s own suggestions — from your history and favourites — work either way and never leave this computer.';
  if (sw) { sw.disabled = !engine.suggests; }
  if (!el) { return; }
  el.textContent = engine.suggests
    ? 'Ask ' + engine.name + ' for suggestions as you type. Off by default, and worth leaving off: what you type in the ' +
      'address bar goes to ' + engine.name + ' as you type it, not only what you search for. Never from a private window, ' +
      'never a web address, and changing the search engine switches this off again. ' + own
    : engine.name + ' doesn’t offer suggestions, so nothing you type is sent while it is your search engine. ' + own;
}
suggestRow();

/* M4.8 (bug 77) — ring whichever tile is in force. Reads the row rather than a stored copy, so
   it is right whether the value came from the store, from a Reset, or from a click just now. */
/* M4.9 — Bird News, "Right now": what each feed answered the last time it was asked. Built
   with DOM text, never markup — a feed's name for one of your own addresses is its host name,
   which came off the internet. */
function nwAgo(ms){
  if (!ms) { return ''; }
  var s = Math.max(0, (Date.now() - ms) / 1000);
  if (s < 90) { return 'just now'; }
  if (s < 3600) { return Math.round(s / 60) + ' min ago'; }
  var h = Math.round(s / 3600); return h < 48 ? h + (h === 1 ? ' hour ago' : ' hours ago') : Math.round(h / 24) + ' days ago';
}
window.__aviaryNewsStatus = function(n){
  var el = document.getElementById('newsstatus');
  /* Bug 82: "Check now" is quiet from the press until this answer, so it cannot be pressed eight
     times in two seconds. */
  var chk = document.querySelector('.btn[data-cmd="newsCheck"]');
  if (chk) { chk.disabled = false; chk.textContent = 'Check now'; }
  if (!el || !n) { return; }
  el.textContent = '';
  function line(name, text){
    var s = document.createElement('span');
    if (name) { var b = document.createElement('b'); b.textContent = name; s.appendChild(b); s.appendChild(document.createTextNode(' — ')); }
    s.appendChild(document.createTextNode(text));
    el.appendChild(s);
  }
  if (!n.on) { line('', 'Bird News is switched off, so nothing is being fetched.'); return; }
  var feeds = n.feeds || [];
  if (!feeds.length) { line('', 'Every feed is switched off, so nothing is being fetched.'); }
  feeds.forEach(function(f){
    var when = f.at ? ' · ' + nwAgo(f.at) : '';
    line(f.name,
      f.state === 'ok' ? f.stories + (f.stories === 1 ? ' story' : ' stories') + when + (f.note ? ' · ' + f.note : '')
    : f.state === 'unchanged' ? 'nothing new, ' + f.stories + ' held' + when + (f.note ? ' · ' + f.note : '')
    : f.state === 'failed' ? (f.why || 'no answer') + when + (f.stories ? ' — ' + f.stories + ' stories kept from before' : '')
    : 'waiting for the first check');
  });
  (n.problems || []).forEach(function(p){ line('Not used', p.line + ' — ' + p.why); });
};
window.__aviaryNewsStatus(window.__aviaryNews);

/* ── Safety Check (M4.9) ─────────────────────────────────────────────────────
   The host works it out (SafetyCheck.cs) - it knows which sites have Shields lowered, how old the
   lists are, and what the engine was launched with - and the page draws it. Built with DOM text. */
function safetyRun(){
  var sum = document.getElementById('sc-sum');
  if (sum) { sum.textContent = 'Checking…'; }
  post({type:'command', name:'safetyCheck'});
}
window.__aviarySafety = function(list){
  var box = document.getElementById('sc-list'), sum = document.getElementById('sc-sum');
  if (!box || !sum) { return; }
  list = Array.isArray(list) ? list : [];
  var of = function(level){ return list.filter(function(f){ return f.level === level; }); };
  var warn = of('warn').length, ok = of('ok').length, total = warn + ok;
  sum.textContent = warn === 0 ? 'Everything Aviary checks is as safe as it can be.'
                  : warn === 1 ? '1 thing could be safer.' : warn + ' things could be safer.';

  /* The score counts only what is plainly safer one way: a choice (info) or an offer (tip) is not a fault. */
  var sub = document.getElementById('sc-sub'), ring = document.getElementById('sc-ring'), score = document.getElementById('sc-score');
  if (sub) {
    var notes = of('info').length, tips = of('tip').length;
    sub.textContent = ok + ' of ' + total + ' protections are on' +
      (notes ? ' · ' + notes + (notes === 1 ? ' choice' : ' choices') + ' worth knowing' : '') +
      (tips ? ' · ' + tips + ' stronger ' + (tips === 1 ? 'setting' : 'settings') + ' on offer' : '') +
      '. Checked on this computer; nothing is sent anywhere.';
  }
  if (ring) {
    ring.style.setProperty('--p', total ? Math.round(ok / total * 100) : 100);
    ring.setAttribute('data-level', warn ? 'warn' : 'ok');
  }
  if (score) { score.textContent = ok + '/' + total; }
  var all = document.getElementById('sc-fixall');
  if (all) {
    var fixable = of('warn').filter(function(f){ return !!f.fixKey; }).length;
    all.hidden = fixable < 2;
    all.disabled = false;
  }

  box.textContent = '';
  /* The ones to act on first, then the choices worth knowing, then what is on offer, then what is already fine. */
  [['warn', 'Needs attention', '!'], ['info', 'Worth knowing', 'i'], ['tip', 'Stronger, if you want it', '+'], ['ok', 'Protected', '✓']]
  .forEach(function(kind){
    var found = of(kind[0]);
    if (!found.length) { return; }
    var h = document.createElement('h2'); h.className = 'upd-h'; h.textContent = kind[1] + ' (' + found.length + ')';
    box.appendChild(h);
    var group = document.createElement('div'); group.className = 'group';
    found.forEach(function(f){
      var row = document.createElement('div'); row.className = 'row sc-row';
      row.setAttribute('data-sc-id', f.id); row.setAttribute('data-sc-level', f.level);
      var dot = document.createElement('span'); dot.className = 'sc-dot sc-' + f.level;
      dot.textContent = kind[2];
      var t = document.createElement('div'); t.className = 'row__t';
      var b = document.createElement('b'); b.textContent = f.title;
      if (f.area) { var area = document.createElement('i'); area.className = 'sc-area'; area.textContent = f.area; b.appendChild(area); }
      t.appendChild(b);
      if (f.detail) { var d = document.createElement('span'); d.textContent = f.detail; t.appendChild(d); }
      row.appendChild(dot); row.appendChild(t);
      if (f.fixLabel) {
        var btn = document.createElement('button'); btn.className = 'btn'; btn.textContent = f.fixLabel;
        if (f.fixKey) { btn.setAttribute('data-sc-fix', f.fixKey); }
        if (f.goto) { btn.setAttribute('data-sc-goto', f.goto); }
        row.appendChild(btn);
      }
      group.appendChild(row);
    });
    box.appendChild(group);
  });
};
main.addEventListener('click', function(e){
  if (e.target.closest('#sc-again')) { safetyRun(); return; }
  var fixAll = e.target.closest('#sc-fixall');
  if (fixAll) { fixAll.disabled = true; post({type:'command', name:'safetyFixAll'}); return; }
  var fix = e.target.closest('[data-sc-fix]');
  if (fix) { fix.disabled = true; post({type:'command', name:'safetyFix', arg: fix.getAttribute('data-sc-fix')}); return; }
  var go = e.target.closest('[data-sc-goto]');
  if (go) {
    var target = go.getAttribute('data-sc-goto');
    if (target.indexOf('cmd:') === 0) {
      /* A command the host runs. Updating the lists takes a few seconds, so the list is read
         again after it; forgetting the insecure-site choices answers by itself; restart needs no answer. */
      var name = target.substring(4);
      go.disabled = true;
      if (name === 'listsUpdate') { go.textContent = 'Updating…'; setTimeout(safetyRun, 6000); }
      post({type:'command', name: name});
    } else { showPane(target); }
  }
});

/* M4.9 — Forgetful sites. Site names are shown as text, never markup. */
window.__aviaryForgetList = function(list){
  var box = document.getElementById('forgetlist');
  if (!box) { return; }
  box.textContent = '';
  if (!list || !list.length) { var none = document.createElement('i'); none.textContent = 'No site is set to be forgotten.'; box.appendChild(none); return; }
  list.forEach(function(f){
    var row = document.createElement('span'); row.className = 'fg__row';
    var b = document.createElement('b'); b.textContent = f.site; row.appendChild(b);
    var when = document.createElement('em');
    var dueText = '';
    if (f.done) { dueText = ' · closed, and forgotten'; }
    else if (f.due) { var mins = Math.max(0, Math.round((f.due - Date.now()) / 60000)); dueText = mins < 1 ? ' · forgetting now' : ' · closed, forgotten in ' + (mins < 90 ? mins + ' min' : Math.round(mins / 60) + ' h'); }
    when.textContent = f.label + dueText; row.appendChild(when);
    var stop = document.createElement('button'); stop.className = 'btn'; stop.textContent = 'Stop forgetting';
    stop.setAttribute('data-forget-stop', f.site); row.appendChild(stop);
    box.appendChild(row);
  });
};
window.__aviaryForgetList(window.__aviaryForget);
main.addEventListener('click', function(e){
  var stop = e.target.closest('[data-forget-stop]');
  if (stop) { stop.disabled = true; post({type:'command', name:'forgetStop', arg: stop.getAttribute('data-forget-stop')}); }
});

/* Beta Prep 2: light the picture of the look the menu shows. */
function lookTiles(){
  var sel = document.querySelector('.sel[data-key="look"] .sel__btn span');
  var now = sel ? sel.textContent.trim() : saved('look', 'Classic');
  [].forEach.call(document.querySelectorAll('.looktile'), function(t){
    t.setAttribute('aria-pressed', t.getAttribute('data-look') === now ? 'true' : 'false');
  });
}
function iconTiles(){
  var sel = document.querySelector('.sel[data-key="appIcon"] .sel__btn span');
  var now = sel ? sel.textContent.trim() : saved('appIcon', 'Blue tile');
  [].forEach.call(document.querySelectorAll('.icotile'), function(t){
    t.setAttribute('data-on', t.getAttribute('data-tile') === now ? 'true' : 'false');
  });
}
iconTiles();
lookTiles();

var diagList = document.getElementById('diaglist');
if (diagList && DIAG.categories){
  var ol = document.createElement('ol');
  DIAG.categories.forEach(function(c){
    var li = document.createElement('li');
    var b = document.createElement('b');
    b.textContent = c.name;
    li.appendChild(b);
    li.appendChild(document.createTextNode(' — ' + c.plain));
    ol.appendChild(li);
  });
  diagList.appendChild(ol);

  var never = document.createElement('p');
  never.className = 'more__h';
  never.textContent = 'Excluded data sources and masking';
  diagList.appendChild(never);

  var ul = document.createElement('ul');
  (DIAG.never || []).forEach(function(n){
    var li = document.createElement('li');
    li.textContent = n;
    ul.appendChild(li);
  });
  diagList.appendChild(ul);

  [DIAG.masking, DIAG.stays].forEach(function(t){
    if (!t) { return; }
    var p = document.createElement('p');
    p.textContent = t;
    diagList.appendChild(p);
  });
}

/* The side menu's selection: one pill that travels to the item picked (M4.5). */
var navPill = document.createElement('div');
navPill.className = 'nav-pill';
nav.insertBefore(navPill, nav.firstChild);
function placeNavPill(b, instant){
  if (!b) { return; }
  if (instant) { navPill.style.transition = 'none'; }
  navPill.style.transform = 'translateY(' + b.offsetTop + 'px)';
  navPill.style.height = b.offsetHeight + 'px';
  if (instant) { void navPill.offsetWidth; navPill.style.transition = ''; }
}

/* Each pane's rows arrive one after another: their order, capped so a long pane is quick. */
function staggerRows(pane){
  pane.querySelectorAll('.row,.bld,.hero,h2.upd-h').forEach(function(r, i){ r.style.setProperty('--i', Math.min(i, 14)); });
}

function showPane(id){
  var pane = document.getElementById('pane-' + id);
  if (!pane) { return; }
  /* A pane with a parent (Legal's documents) lights its parent's button in the side menu. */
  var b = nav.querySelector('button[data-target="' + (pane.getAttribute('data-parent') || id) + '"]');
  if (!b) { return; }
  nav.querySelectorAll('button[data-target]').forEach(function(x){ x.removeAttribute('aria-current'); });
  b.setAttribute('aria-current','true');
  placeNavPill(b, false);
  staggerRows(pane);
  document.querySelectorAll('.pane').forEach(function(p){ p.classList.remove('on'); });
  pane.classList.add('on');
  main.scrollTop = 0;
  if (id === 'safety') { safetyRun(); }
  if (id === 'quik') { quikStatsAsk(); }
  storageWatch();
  perfWatch();
}

staggerRows(document.querySelector('.pane.on') || document.body);
placeNavPill(nav.querySelector('button[aria-current="true"]'), true);
window.addEventListener('resize', function(){ placeNavPill(nav.querySelector('button[aria-current="true"]'), true); });

nav.addEventListener('click', function(e){
  var b = e.target.closest('button[data-target]');
  if (b) { showPane(b.getAttribute('data-target')); }
});

function closeAllPopups(except){
  document.querySelectorAll('.sel').forEach(function(s){
    if (s === except) { return; }
    s.querySelector('.sel__pop').hidden = true;
    s.querySelector('.sel__btn').setAttribute('aria-expanded','false');
  });
}

main.addEventListener('click', function(e){
  /* Beta Prep 2: a look picture presses its own row's menu option, so the setting has one sender. */
  var lookTile = e.target.closest('.looktile');
  if (lookTile){
    var wanted = document.querySelector('.sel[data-key="look"] .sel__opt[data-v="' + lookTile.getAttribute('data-look') + '"]');
    if (wanted && wanted.getAttribute('aria-selected') !== 'true') { wanted.click(); }
    lookTiles();
    return;
  }

  /* First: a goto button also wears .btn, and the .btn branch at the bottom posts a command. */
  var go = e.target.closest('button[data-goto]');
  if (go){
    closeAllPopups(null);
    if (!go.disabled) { showPane(go.getAttribute('data-goto')); }
    return;
  }

  var modeBtn = e.target.closest('button[data-site-mode]');
  if (modeBtn){
    if (modeBtn.getAttribute('aria-pressed') === 'true') { return; }
    var seg = modeBtn.closest('.segsm');
    if (seg) { seg.querySelectorAll('button').forEach(function(b){ b.setAttribute('aria-pressed','false'); }); }
    modeBtn.setAttribute('aria-pressed','true');
    post({type:'command', name:'shieldsSiteMode', arg: modeBtn.getAttribute('data-site-mode')});
    return;
  }

  var enclaveSite = e.target.closest('button[data-enclave-site]');
  if (enclaveSite){
    enclaveSite.disabled = true;
    post({type:'command', name:'enclaveStopAllowing', arg: enclaveSite.getAttribute('data-enclave-site')});
    return;
  }

  var resetSite = e.target.closest('button[data-site-reset]');
  if (resetSite){
    resetSite.disabled = true;
    post({type:'command', name:'shieldsSiteReset', arg: resetSite.getAttribute('data-site-reset')});
    return;
  }

  var save = e.target.closest('button[data-save]');
  if (save && !save.disabled){
    var wrap = save.closest('.ta');
    var key = save.getAttribute('data-save');
    var text = wrap.querySelector('textarea').value;
    SAVED[key] = text;
    sendSetting(key, text);
    var said = wrap.querySelector('.ta__said');
    if (said) { said.textContent = 'Reading the rules…'; }
    return;
  }

  var shieldsBtn = e.target.closest('button[data-shields-site]');
  if (shieldsBtn){
    shieldsBtn.disabled = true;
    post({type:'command', name:'shieldsSiteUp', arg: shieldsBtn.getAttribute('data-shields-site')});
    return;
  }

  var siteBtn = e.target.closest('button[data-site]');
  if (siteBtn){
    siteBtn.disabled = true;
    post({type:'command', name:'siteDataRemove', arg: siteBtn.getAttribute('data-site')});
    return;
  }

  var sw = e.target.closest('.sw');
  if (sw && !sw.disabled){
    var on = sw.getAttribute('aria-checked') !== 'true';
    sw.setAttribute('aria-checked', on ? 'true' : 'false');
    sendSetting(sw.getAttribute('data-key'), on);
    restartNote(sw.getAttribute('data-key'), on);
    closeAllPopups(null);
    return;
  }

  var opt = e.target.closest('.sel__opt');
  if (opt){
    var host = opt.closest('.sel');
    /* Picking what is already chosen changes nothing and sends nothing — it used to save it
       again, and choosing your own search engine again would have switched suggestions off. */
    var unchanged = opt.getAttribute('aria-selected') === 'true';
    host.querySelectorAll('.sel__opt').forEach(function(o){ o.setAttribute('aria-selected','false'); });
    opt.setAttribute('aria-selected','true');
    host.querySelector('.sel__btn span').textContent = opt.getAttribute('data-v');
    host.querySelector('.sel__pop').hidden = true;
    host.querySelector('.sel__btn').setAttribute('aria-expanded','false');
    if (unchanged) { return; }
    syncSelects(host.getAttribute('data-key'), opt.getAttribute('data-v'), host);
    sendSetting(host.getAttribute('data-key'), opt.getAttribute('data-v'));
    restartNote(host.getAttribute('data-key'), opt.getAttribute('data-v'));
    if (host.getAttribute('data-key') === 'searchEngine') { suggestRow(); }
    if (host.getAttribute('data-key') === 'appIcon') { iconTiles(); }
    if (host.getAttribute('data-key') === 'look') { lookTiles(); }
    return;
  }

  var selBtn = e.target.closest('.sel__btn');
  if (selBtn){
    var sel = selBtn.closest('.sel');
    var pop = sel.querySelector('.sel__pop');
    var opening = pop.hidden;
    closeAllPopups(sel);
    pop.hidden = !opening;
    selBtn.setAttribute('aria-expanded', opening ? 'true' : 'false');
    return;
  }

  closeAllPopups(null);

  var btn = e.target.closest('.btn[data-cmd]');
  if (btn && !btn.disabled) {
    var cmd = btn.getAttribute('data-cmd');
    sendCommand(cmd);
    /* Bug 82: "Check now" goes quiet in the SAME step as it is sent, so the answer cannot arrive
       first. Deferred with setTimeout it did, on a fast machine: the answer woke the button,
       then the late disable put it back to sleep for good. __aviaryNewsStatus wakes it. */
    if (cmd === 'newsCheck') { btn.disabled = true; btn.textContent = 'Checking…'; }
  }
});

nav.addEventListener('click', function(){ closeAllPopups(null); });
main.addEventListener('scroll', function(){ closeAllPopups(null); }, true);
document.addEventListener('keydown', function(e){ if (e.key === 'Escape') { closeAllPopups(null); } });

/* Every keyed control has now rendered, so SEED holds this page's literal defaults for all
   of them. Handing them up is what registers them with the store — after this, the host's
   snapshot covers everything the page can draw, and a control cannot save a value it then
   fails to read back. */
post({type:'schema', values:SEED});

/* After the schema, so the store has registered every key before the host compares. */
post({type:'rendered', values:RENDERED});

/* Host to page, deliberately one-way and silent: it must NOT post anything back, or Ctrl+D
   flipping the favourites bar on would ping-pong with the host forever. */
window.__aviaryApply = function(key, value){
  var k = (window.CSS && CSS.escape) ? CSS.escape(key) : key;

  var sw = document.querySelector('.sw[data-key="' + k + '"]');
  /* M6: and its "Restart Aviary" note follows - "Turn All Off" arrives here, not as a click. */
  if (sw){ sw.setAttribute('aria-checked', value ? 'true' : 'false'); restartNote(key, !!value); return; }

  if (!document.querySelector('.sel[data-key="' + k + '"]')) { return; }
  syncSelects(key, value, null);
  restartNote(key, String(value));
  if (key === 'searchEngine') { suggestRow(); }
  if (key === 'look') { lookTiles(); }
};

/* ══ STORAGE USAGE (M4.5) ═══════════════════════════════════════════════════
   Measured by the host when this pane opens and on Refresh; drawn with textContent (paths hold
   backslashes, and nothing here should ever be read as markup). */
/* Stable nodes keep expanded sections, keyboard focus and controls intact between samples. */
function liveText(el, value){
  var text = value == null ? '—' : String(value);
  if (el && el.textContent !== text) { el.textContent = text; }
}
function liveList(box, items, keyOf, make, update){
  var map = box._liveRows || (box._liveRows = new Map()), keep = new Set();
  var focused = document.activeElement, hadFocus = box.contains(focused);
  var cursor = box.firstElementChild;
  items.forEach(function(item){
    var key = String(keyOf(item)); keep.add(key);
    var node = map.get(key);
    if (!node) { node = make(item); map.set(key, node); }
    update(node, item);
    if (node === cursor) { cursor = cursor.nextElementSibling; }
    else { box.insertBefore(node, cursor); }
  });
  map.forEach(function(node, key){ if (!keep.has(key)) { node.remove(); map.delete(key); } });
  if (hadFocus && focused.isConnected && document.activeElement !== focused) { focused.focus({preventScroll:true}); }
}
function liveFacts(box, rows){
  liveList(box, rows, function(r){ return r[0]; }, function(){
    var row = document.createElement('div'); row.style.display = 'contents';
    row.appendChild(document.createElement('dt')); row.appendChild(document.createElement('dd')); return row;
  }, function(row, r){ liveText(row.firstChild, r[0]); liveText(row.lastChild, r[1]); });
}
function liveParts(box, items){
  liveList(box, items, function(i){ return i.label; }, function(){
    var row = document.createElement('div'); row.appendChild(document.createElement('b')); row.appendChild(document.createElement('i')); return row;
  }, function(row, i){ liveText(row.firstChild, i.label); row.firstChild.title = i.label;
    liveText(row.lastChild, stSize(i.bytes) + ' · ' + i.files.toLocaleString() + (i.files === 1 ? ' file' : ' files')); });
}
function stSize(b){
  return sizeText(b);
}
function stBytes(b){ return Math.max(0, Number(b) || 0).toLocaleString() + ' bytes'; }
function renderStorage(){
  return '<div class="group st-hero" id="st-hero"><div class="st-total" id="st-total">Measuring…</div>' +
    '<div class="st-sub" id="st-sub">Counting files in Aviary and this profile.</div>' +
    '<div class="st-live"><span id="st-status">Live while this page is visible</span><span id="st-cadence"></span></div>' +
    '<div class="st-bar" id="st-bar" role="img" aria-label="Storage by category"></div><div class="st-tip" id="st-tip" hidden></div></div>' +
    '<div class="group" id="st-cats"></div>' +
    '<div class="group"><div class="row"><div class="row__t"><b>Where it lives</b>' +
    '<span>Aviary itself<span class="path" id="st-install"></span></span><span>Your profile<span class="path" id="st-profile"></span></span></div>' +
    '<div class="btns"><button class="btn" id="st-refresh">Measure again</button></div></div></div><p class="lede upd-foot" id="st-foot"></p>';
}
var ST = {on:false, busy:false, timer:0, timeout:0, last:null, delay:2000};
function storageVisible(){ var p = document.getElementById('pane-storage'); return !!p && p.classList.contains('on') && !document.hidden; }
function storageSchedule(){
  clearTimeout(ST.timer); ST.timer = 0;
  if (ST.on && !ST.busy) { ST.timer = setTimeout(storageMeasure, ST.delay); }
}
function storageBusy(on){
  ST.busy = on; clearTimeout(ST.timeout); ST.timeout = 0;
  var refresh = document.getElementById('st-refresh'); if (refresh) { refresh.setAttribute('aria-disabled', String(on)); }
  var cats = document.getElementById('st-cats'); if (cats) { cats.setAttribute('aria-busy', String(on)); }
  if (cats) { cats.querySelectorAll('[data-action="cache"],[data-action="gpu"]').forEach(function(b){ b.setAttribute('aria-disabled', String(on)); }); }
  if (on) {
    liveText(document.getElementById('st-status'), ST.last ? 'Refreshing · previous snapshot stays visible' : 'Measuring…');
    ST.timeout = setTimeout(function(){ window.__aviaryStorageError('The measurement has not answered yet. Retrying while this page is open.'); }, 60000);
  }
}
function storageMeasure(){
  if (!storageVisible() || ST.busy) { return; }
  storageBusy(true); post({type:'command', name:'storageMeasure'});
}
function storageAction(name, arg){
  if (ST.busy) { return; }
  clearTimeout(ST.timer); storageBusy(true);
  post({type:'command', name:name, arg:arg || ''});
}
function storageWatch(){
  var want = storageVisible();
  if (want === ST.on) { return; }
  ST.on = want; clearTimeout(ST.timer); ST.timer = 0;
  if (want) { if (ST.last) { storageDraw(ST.last); } storageMeasure(); }
}
function storageCategory(c){
  var det = document.createElement('details'); det.className = 'st-cat'; det.dataset.category = c.key;
  det.innerHTML = '<summary><span class="st-chip"></span><span class="st-name"><b></b><span></span></span><span class="st-size"></span>' +
    '<span class="st-pct"><b></b><i class="st-share"></i></span>' + CHEV + '</summary>' +
    '<div class="st-body"><p class="st-plain"></p><dl class="live-facts"></dl><p class="st-extra"></p><div class="st-cap" hidden><i></i></div>' +
    '<div class="live-heading st-sites-title" hidden>Site-specific stores</div><div class="st-parts st-sites"></div>' +
    '<div class="live-heading st-big-title">Largest items</div><div class="st-parts st-big"></div><p class="st-pending"></p><div class="st-actions"></div></div>';
  det.querySelector('.st-chip').style.background = 'var(--st-' + c.key + ')';
  var acts = det.querySelector('.st-actions');
  function action(label, fn, kind){
    var b = document.createElement('button'); b.className = 'btn'; b.textContent = label; b.dataset.action = kind;
    b.addEventListener('click', function(){ fn(det._snapshot); }); acts.appendChild(b);
  }
  if (c.key === 'cache') {
    action('Clear cached files', function(){ storageAction('storageClearCache'); }, 'cache');
    action('Clear graphics caches at the next launch', function(d){ storageAction('storageClearGpu', d.gpuPending ? 'off' : 'on'); }, 'gpu');
  }
  if (['sites','secrets','diagnostics'].indexOf(c.key) >= 0) {
    action('Manage in Privacy', function(){ showPane(c.key === 'secrets' ? 'autofill' : 'privacy'); }, 'privacy');
  }
  return det;
}
function storageDraw(d){
  var total = document.getElementById('st-total'); if (!total) { return; }
  var partial = d.complete === false;
  liveText(total, (partial ? 'At least ' : '') + stSize(d.bytes));
  liveText(document.getElementById('st-sub'), stSize(d.onDisk) + (d.diskEstimatedFiles ? ' estimated on disk' : ' allocated on disk') + ' · ' + d.files.toLocaleString() + ' files · ' + Math.round(d.ms) + ' ms to scan');
  var status = document.getElementById('st-status'); status.classList.toggle('st-warning', partial);
  liveText(status, (partial ? 'Partial snapshot' : 'Live snapshot') + ' · measured ' + (d.atSeconds || d.at));
  liveText(document.getElementById('st-cadence'), (ST.delay / 1000).toFixed(0) + ' s between scans');
  var bar = document.getElementById('st-bar'), tip = document.getElementById('st-tip'); tip.hidden = true;
  liveList(bar, d.categories.filter(function(c){ return c.bytes > 0; }), function(c){ return c.key; }, function(c){
    var seg = document.createElement('i'); seg.style.background = 'var(--st-' + c.key + ')';
    seg.addEventListener('mouseenter', function(){
      var c = seg._category; liveText(tip, c.name + ' · ' + stSize(c.bytes) + ' · ' + (100 * c.bytes / Math.max(ST.last.bytes, 1)).toFixed(1) + '%'); tip.hidden = false;
      var host = document.getElementById('st-hero').getBoundingClientRect(), r = seg.getBoundingClientRect();
      tip.style.left = Math.max(8, Math.min(r.left - host.left, host.width - tip.offsetWidth - 8)) + 'px'; tip.style.top = r.bottom - host.top + 8 + 'px';
    });
    seg.addEventListener('mouseleave', function(){ tip.hidden = true; }); return seg;
  }, function(seg, c){ seg._category = c; seg.style.flex = String(c.bytes / Math.max(d.bytes, 1)); seg.setAttribute('aria-label', c.name + ', ' + stSize(c.bytes)); });
  liveList(document.getElementById('st-cats'), d.categories, function(c){ return c.key; }, storageCategory, function(det, c){
    det._snapshot = d;
    liveText(det.querySelector('.st-name b'), c.name);
    liveText(det.querySelector('.st-name > span'), c.files.toLocaleString() + ' files · ' + stSize(c.onDisk) + (d.diskEstimatedFiles ? ' on disk (some estimates)' : ' on disk'));
    liveText(det.querySelector('.st-size'), stSize(c.bytes));
    var share = 100 * c.bytes / Math.max(d.bytes, 1);
    liveText(det.querySelector('.st-pct b'), share.toFixed(1) + '%');
    det.querySelector('.st-share').style.setProperty('--w', share + '%'); det.querySelector('.st-share').style.setProperty('--c', 'var(--st-' + c.key + ')');
    liveText(det.querySelector('.st-plain'), c.plain);
    liveFacts(det.querySelector('.live-facts'), [['File content', stBytes(c.bytes)], [d.diskEstimatedFiles ? 'On disk (some estimates)' : 'Allocated on disk', stBytes(c.onDisk)], ['Files counted', c.files.toLocaleString()], ['Share of measured content', share.toFixed(2) + '%']]);
    var extra = '', cap = det.querySelector('.st-cap');
    if (c.key === 'diagnostics') { extra = stSize(c.bytes) + ' of ' + stSize(d.capBytes) + ' allowed. The oldest data is removed when the limit is reached.'; cap.hidden = false; cap.firstChild.style.width = Math.min(100, 100 * c.bytes / Math.max(d.capBytes, 1)) + '%'; }
    if (c.key === 'sites') {
      extra = (d.siteCount || (d.sites || []).length) + ' site-specific stores. ' + stSize(d.sitesShared || 0) + ' is shared between sites and cannot be assigned to one site here.';
      if (d.sitesOtherBytes) { extra += ' Other site-specific stores account for ' + stSize(d.sitesOtherBytes) + '.'; }
      det.querySelector('.st-sites-title').hidden = !(d.sites || []).length; liveParts(det.querySelector('.st-sites'), d.sites || []);
    }
    liveText(det.querySelector('.st-extra'), extra); det.querySelector('.st-extra').hidden = !extra;
    var biggest = c.biggest || []; det.querySelector('.st-big-title').hidden = !biggest.length; liveParts(det.querySelector('.st-big'), biggest);
    liveText(det.querySelector('.st-pending'), c.key === 'cache' ? (d.gpuPending ? 'Graphics caches will be cleared at the next launch.' : 'Graphics shader caches stay open until Aviary restarts.') : '');
    var gpu = det.querySelector('[data-action="gpu"]'); if (gpu) { liveText(gpu, d.gpuPending ? 'Don’t clear graphics caches' : 'Clear graphics caches at the next launch'); }
    var clear = det.querySelector('[data-action="cache"]'); if (clear) { clear.disabled = c.bytes === 0; }
  });
  liveText(document.getElementById('st-install'), d.install); liveText(document.getElementById('st-profile'), d.profile);
  var limitations = 'Only this installation and profile are counted: other Aviary copies, downloads outside the profile and the shared WebView runtime are excluded. Sizes switch automatically between B, KB, MB and GB (1 KB = 1,000 bytes; 1 MB = 1,000,000 bytes). Allocated disk space can be smaller for sparse or compressed files. Folder entries and filesystem metadata are not included. Files can change during a scan.';
  if (d.diskEstimatedFiles) { limitations += ' Allocation was estimated for ' + d.diskEstimatedFiles + ' files.'; }
  if (d.skippedEntries || d.skippedDirectories) { limitations += ' Could not read ' + (d.skippedEntries || 0) + ' entries and ' + (d.skippedDirectories || 0) + ' folders; totals are incomplete.'; }
  if (d.reparsePointsSkipped) { limitations += ' Skipped ' + d.reparsePointsSkipped + ' links/junctions to avoid leaving the measured folders.'; }
  if (d.hardLinkDuplicates) { limitations += ' Hard links retain each path’s file content size, while their shared disk allocation is counted once.'; }
  liveText(document.getElementById('st-foot'), limitations);
}
window.__aviaryStorage = function(d){
  window.__aviaryStorageLast = d; storageBusy(false); ST.last = d;
  ST.delay = Math.max(2000, Math.min(10000, Math.ceil((d.ms || 0) * 4 / 1000) * 1000));
  if (storageVisible()) { storageDraw(d); } storageSchedule();
};
window.__aviaryStorageError = function(message){
  storageBusy(false); ST.delay = 5000;
  liveText(document.getElementById('st-status'), String(message || 'Storage could not be measured. Retrying.'));
  document.getElementById('st-status').classList.add('st-warning');
  if (!ST.last) { liveText(document.getElementById('st-total'), 'Unavailable'); }
  storageSchedule();
};
main.addEventListener('click', function(e){ if (e.target.closest('#st-refresh')) { storageMeasure(); } });

/* Performance: only new host samples enter the graphs; sorting only redraws stable rows. */
function renderPerf(){
  function card(id, label, sub){
    return '<details class="pf-card" id="pf-' + id + '"><summary aria-label="' + label + ' details"><span class="pf-k">' + label + '</span><b class="pf-v">—</b><span class="pf-s">' + sub + '</span>' +
      '<svg class="pf-spark" viewBox="0 0 60 30" preserveAspectRatio="none" aria-hidden="true"><path class="pf-area"/><path class="pf-trace"/></svg></summary><div class="pf-detail"><p></p></div></details>';
  }
  return '<div class="pf-cards">' + card('mem','Memory','Private resident memory') + card('cpu','Processor','Of the whole processor') + card('gpu','Graphics','Aviary’s busiest GPU engine') + card('gmem','Graphics memory','Dedicated GPU allocation') + '</div>' +
    '<p class="pf-live" id="pf-live">Waiting for a measurement…</p>' +
    '<div class="group"><div class="row"><div class="row__t"><b>How quickly Aviary answers</b><span id="pf-ui">Measuring…</span></div></div>' +
    '<div class="row"><div class="row__t"><b>Shields’ work</b><span id="pf-blocker">Measuring…</span></div></div>' +
    '<div class="row"><div class="row__t"><b>This session</b><span id="pf-session">Measuring…</span></div></div>' +
    '<div class="row"><div class="row__t"><b>Memory, in full</b><span id="pf-mem2">Measuring…</span></div></div>' +
    '<div class="row"><div class="row__t"><b>What the graphics card was doing</b><span id="pf-gpuwork">Measuring…</span></div></div></div>' +
    '<h2 class="upd-h">Tabs</h2><div class="group pf-table" id="pf-tabs"></div><h2 class="upd-h">Aviary’s processes</h2><div class="group pf-table" id="pf-procs"></div><p class="lede upd-foot" id="pf-foot"></p>';
}
var PF = {mem:[], cpu:[], gpu:[], gmem:[]}, PF_SORT = 'memory', PF_PSORT = 'none', PF_LAST = null, PF_SAMPLE = null;
var PF_NOTES = {}, PF_PENDING = {};
function pfNumber(n){ return typeof n === 'number' && isFinite(n) && n >= 0; }
function pfSizeText(n){ return !pfNumber(n) ? '—' : sizeText(n * 1048576); }
function pfPctText(n){ return !pfNumber(n) ? '—' : n.toFixed(n < 10 ? 1 : 0) + '%'; }
function pfDuration(s){ return s < 60 ? s + ' s' : s < 3600 ? Math.floor(s / 60) + ' min' : Math.floor(s / 3600) + ' h ' + Math.floor(s % 3600 / 60) + ' min'; }
function pfSpark(id, value, at, append){
  var arr = PF[id], card = document.getElementById('pf-' + id); if (!card) { return; }
  if (append) { arr.push({at:at, value:pfNumber(value) ? value : null}); }
  while (arr.length && (at - arr[0].at > 60000 || arr.length > 120)) { arr.shift(); }
  var max = arr.reduce(function(m,p){ return Math.max(m,p.value || 0); },0) * 1.15 || 1;
  var trace = '', area = '', segment = [], lastAt = null;
  function finish(){ if (!segment.length) { return; } trace += 'M' + segment.join(' L') + ' '; area += 'M' + segment[0].split(',')[0] + ',30 L' + segment.join(' L') + ' L' + segment[segment.length-1].split(',')[0] + ',30 Z '; segment = []; }
  arr.forEach(function(p){
    if (p.value == null || (lastAt != null && p.at - lastAt > 12000)) { finish(); }
    if (p.value != null) { segment.push((60 - (at - p.at) / 1000).toFixed(2) + ',' + (30 - p.value / max * 28).toFixed(2)); }
    lastAt = p.at;
  }); finish();
  card.querySelector('.pf-trace').setAttribute('d',trace); card.querySelector('.pf-area').setAttribute('d',area);
}
function pfHeat(v,max,floor){ return !pfNumber(v) || max <= 0 || v < floor ? 0 : v / max >= .66 ? 3 : v / max >= .33 ? 2 : v / max >= .12 ? 1 : 0; }
function pfMax(list,key){ return list.reduce(function(m,p){ return Math.max(m,p[key] || 0); },0); }
function pfRow(name,sub,nums,tag){
  var row = document.createElement(tag || 'div'); row.className = 'pf-row';
  var n = document.createElement('div'); n.className = 'pf-n'; n.appendChild(document.createElement('b')); n.appendChild(document.createElement('span')); row.appendChild(n);
  row._cells = nums.map(function(){ var cell=document.createElement('div'); cell.className='pf-num'; row.appendChild(cell); return cell; }); pfRowUpdate(row,name,sub,nums); return row;
}
function pfRowUpdate(row,name,sub,nums){
  liveText(row.querySelector('.pf-n b'),name); liveText(row.querySelector('.pf-n span'),sub || ''); row.querySelector('.pf-n span').hidden = !sub;
  nums.forEach(function(v,i){ var cell=row._cells[i], obj=v && typeof v==='object'; liveText(cell,obj?v.v:v); cell.classList.toggle('pf-opt',!!(obj&&v.opt)); if(obj&&v.heat){cell.dataset.heat=v.heat;}else{cell.removeAttribute('data-heat');} });
}
function pfHead(box,kind){
  var labels=kind==='tabs'?['Memory','Processor','Graphics','Data']:['Process','Memory','Processor','Graphics','GPU mem','Handles'];
  var keys=kind==='tabs'?['memory','cpu','gpu','data']:['pid','memory','cpu','gpu','gpuMemory','handles'];
  var head=pfRow(kind==='tabs'?'Tab':'Part of Aviary','',labels); head.classList.add('pf-head');
  head._cells.forEach(function(cell,i){
    if(kind!=='tabs'&&i>=4){cell.classList.add('pf-opt');}
    var b=document.createElement('button');b.type='button';b.textContent=labels[i];b.dataset.sort=keys[i];b.title='Sort by '+labels[i];
    b.addEventListener('click',function(){if(kind==='tabs'){PF_SORT=PF_SORT===keys[i]?'none':keys[i];}else{PF_PSORT=PF_PSORT===keys[i]?'none':keys[i];}if(PF_LAST){pfRender(PF_LAST,false);}});cell.textContent='';cell.appendChild(b);
  });
  var rows=document.createElement('div'); rows.className='pf-rows'; box.appendChild(head);box.appendChild(rows);box._head=head;box._rows=rows;
  if(kind!=='tabs'){box._total=pfRow('All of Aviary','',labels);box._total.classList.add('pf-tot');box.appendChild(box._total);}
}
function pfEntry(){
  var det=document.createElement('details');det.className='pf-entry';
  det.appendChild(pfRow('','',[], 'summary'));
  var body=document.createElement('div');body.className='pf-detail';body.innerHTML='<p class="pf-explain"></p><dl class="live-facts"></dl><p class="pf-data-note"></p><div class="st-parts"></div><div class="st-actions"></div>';det.appendChild(body);
  det.addEventListener('toggle',function(){if(det.open&&det._data){pfDetails(det);}});return det;
}
function pfEntryRow(det,name,sub,nums){
  var sum=det.firstElementChild;
  if(!sum._cells.length){nums.forEach(function(){var c=document.createElement('div');c.className='pf-num';sum.appendChild(c);sum._cells.push(c);});}
  pfRowUpdate(sum,name,sub,nums);
}
function pfSort(list,key){ return key==='none'?list:list.sort(function(a,b){var av=a[key],bv=b[key];if(!pfNumber(av)){return pfNumber(bv)?1:0;}if(!pfNumber(bv)){return -1;}return bv-av;}); }
function pfState(tb){ return ({active:'On screen',background:'In the background',saver:'In the background · memory saver',asleep:'Asleep — wakes when selected',ready:'Prepared by Quik'})[tb.state] || ''; }
function pfDetails(det){
  if(det._kind==='tab'){
    var tb=det._data;
    liveText(det.querySelector('.pf-explain'),tb.pid?'Figures belong to renderer process '+tb.pid+(tb.shared?', shared by '+tb.shared+' tabs':'')+'. They are not an isolated allocation for this tab; embedded frames may also use other processes.':'The engine has not assigned a measurable renderer process to this tab.');
    liveFacts(det.querySelector('.live-facts'),[['Process',tb.pid==null?'Not available':String(tb.pid)],['Private resident memory',pfSizeText(tb.memory)],['Private committed memory',pfSizeText(tb.commit)],['Total working set (includes shared pages)',pfSizeText(tb.workingSet)],['Processor, whole computer',pfPctText(tb.cpu)],['Graphics, busiest engine',pfPctText(tb.gpu)],['Declared response data',stBytes(tb.data)],['Responses observed',String(tb.dataResponses||0)],['Responses without a declared length',String(tb.dataUnknown||0)],['Blocked requests',String(tb.blocked||0)]]);
    liveText(det.querySelector('.pf-data-note'),'Data counts declared response lengths while Performance is being watched. Streaming or missing lengths are not included. '+(tb.audio?(tb.muted?'Audio is muted.':'Playing audio.') : ''));
    var buttons=[];if(tb.canSleep){buttons.push({cmd:'sleep:'+tb.id,label:'Sleep'});}if(!tb.ready){buttons.push({cmd:'close:'+tb.id,label:'Close tab'});}
    liveList(det.querySelector('.st-actions'),buttons,function(b){return b.cmd;},function(){var b=document.createElement('button');b.className='btn';return b;},function(b,it){liveText(b,it.label);b.dataset.perfTab=it.cmd;b.disabled=!!(PF_PENDING[it.cmd]&&PF_PENDING[it.cmd]>Date.now());});
  }else{
    var p=det._data,kids=det._kids;
    liveText(det.querySelector('.pf-explain'),(p.about?p.about+' ':'')+'One Windows process. This row is counted once in Aviary’s total. Its associated tabs share these resources; their displayed process figures must not be added together.');
    liveFacts(det.querySelector('.live-facts'),[['Process ID',String(p.pid)],['Private resident memory',pfSizeText(p.memory)],['Private committed memory',pfSizeText(p.commit)],['Total working set (includes shared pages)',pfSizeText(p.workingSet)],['Lifetime peak working set',pfSizeText(p.peak)],['Processor, whole computer',pfPctText(p.cpu)],['Graphics, busiest engine',pfPctText(p.gpu)],['Dedicated GPU memory',pfSizeText(p.gpuMemory)],['Open handles',p.handles==null?'Unavailable':String(p.handles)]]);
    liveList(det.querySelector('.st-parts'),kids,function(t){return t.id;},function(){var r=document.createElement('div');r.appendChild(document.createElement('b'));r.appendChild(document.createElement('i'));return r;},function(r,t){liveText(r.firstChild,t.isPrivate?'Private tab':t.title||'Untitled');liveText(r.lastChild,pfState(t));});
    liveText(det.querySelector('.pf-data-note'),kids.length?'Associated main-frame tabs are listed below. Embedded frames may run elsewhere.':'This process has no associated main-frame tab.');
  }
}
function pfTabs(d){
  var box=document.getElementById('pf-tabs');if(!box._head){pfHead(box,'tabs');}
  box._head.querySelectorAll('button').forEach(function(b){b.setAttribute('aria-pressed',String(b.dataset.sort===PF_SORT));});
  var list=pfSort((d.tabs||[]).slice(),PF_SORT), maxM=pfMax(list,'memory'),maxC=pfMax(list,'cpu'),maxG=pfMax(list,'gpu');
  liveList(box._rows,list,function(tb){return tb.id;},pfEntry,function(det,tb){
    var name=tb.isPrivate?'Private tab':tb.title||'Untitled',note=PF_NOTES[tb.id];
    var sub=note&&note.until>Date.now()?note.text:pfState(tb)+(tb.shared?' · shared process':'')+(tb.own?' · Aviary page':'');
    pfEntryRow(det,name,sub,[{v:pfSizeText(tb.memory),heat:pfHeat(tb.memory,maxM,20)},{v:pfPctText(tb.cpu),heat:pfHeat(tb.cpu,maxC,.5)},{v:pfPctText(tb.gpu),heat:pfHeat(tb.gpu,maxG,.5)},stSize(tb.data)]);
    det._kind='tab';det._data=tb;if(det.open){pfDetails(det);}
  });
}
function pfProcesses(d){
  var box=document.getElementById('pf-procs');if(!box._head){pfHead(box,'processes');}
  box._head.querySelectorAll('button').forEach(function(b){b.setAttribute('aria-pressed',String(b.dataset.sort===PF_PSORT));});
  var list=pfSort((d.processes||[]).slice(),PF_PSORT),maxM=pfMax(list,'memory'),maxC=pfMax(list,'cpu'),maxG=pfMax(list,'gpu');
  var byPid=new Map();(d.tabs||[]).forEach(function(t){if(t.pid!=null){if(!byPid.has(t.pid)){byPid.set(t.pid,[]);}byPid.get(t.pid).push(t);}});
  liveList(box._rows,list,function(p){return p.pid;},pfEntry,function(det,p){
    var kids=byPid.get(p.pid)||[];
    pfEntryRow(det,p.kind,kids.length+' associated '+(kids.length===1?'tab':'tabs'),[String(p.pid),{v:pfSizeText(p.memory),heat:pfHeat(p.memory,maxM,20)},{v:pfPctText(p.cpu),heat:pfHeat(p.cpu,maxC,.5)},{v:pfPctText(p.gpu),heat:pfHeat(p.gpu,maxG,.5)},{v:pfSizeText(p.gpuMemory),opt:true},{v:p.handles==null?'—':String(p.handles),opt:true}]);
    det._kind='process';det._data=p;det._kids=kids;if(det.open){pfDetails(det);}
  });
  pfRowUpdate(box._total,'All of Aviary',list.length+' processes',['',pfSizeText(d.memory),pfPctText(d.cpu),pfPctText(d.gpu),{v:pfSizeText(d.gpuMemory),opt:true},{v:'',opt:true}]);
}
function pfRender(d,append){
  var at=Date.parse(d.sampledAt)||Date.now(), seconds=pfNumber(d.sampleSeconds)?d.sampleSeconds:(d.everySeconds||1), baseline=seconds===0;
  [['mem',d.memory],['cpu',d.cpu],['gpu',d.gpu],['gmem',d.gpuMemory]].forEach(function(p){
    var card=document.getElementById('pf-'+p[0]);liveText(card.querySelector('.pf-v'),p[0]==='cpu'||p[0]==='gpu'?pfPctText(p[1]):pfSizeText(p[1]));pfSpark(p[0],p[1],at,append);
  });
  liveText(document.querySelector('#pf-mem .pf-s'),d.memory==null?'Windows could not read it':'Private resident memory');
  liveText(document.querySelector('#pf-cpu .pf-s'),d.cpu==null?'Warming up / incomplete sample':'Of the whole processor');
  liveText(document.querySelector('#pf-gpu .pf-s'),d.gpu==null?'Not reported / warming up':'Aviary’s busiest GPU engine');
  liveText(document.querySelector('#pf-gmem .pf-s'),d.gpuMemory==null?'Windows is not reporting it':'Dedicated GPU allocation');
  liveText(document.querySelector('#pf-mem .pf-detail p'),'Private resident memory is physical memory used only by each process. Private committed: '+pfSizeText(d.commit)+'. Shared resident pages are excluded from the headline.');
  liveText(document.querySelector('#pf-cpu .pf-detail p'),'CPU time divided by elapsed time and all '+(d.logicalProcessors||'available')+' logical processors. '+(baseline?'This is the baseline; waiting for an elapsed interval.':'This reading covers '+seconds.toFixed(2)+' seconds.')+' A new process needs two samples; an unreadable process makes the total incomplete.');
  liveText(document.querySelector('#pf-gpu .pf-detail p'),'Windows GPU engine counters for Aviary’s process IDs only. The headline uses the busiest physical engine, not the sum of percentages from processes or parallel engines. Unavailable samples are gaps, not zero.');
  liveText(document.querySelector('#pf-gmem .pf-detail p'),'Dedicated GPU allocation reported by Windows for Aviary’s processes. Allocations shared between processes may appear more than once, so this is not whole-card physical occupancy. Shared system graphics memory is excluded. Zero means measured zero; a dash means unavailable.');
  liveText(document.getElementById('pf-live'),'Measured '+new Date(at).toLocaleTimeString()+' · '+(d.measuredProcesses==null?(d.processes||[]).length:d.measuredProcesses)+' of '+(d.expectedProcesses==null?(d.processes||[]).length:d.expectedProcesses)+' processes readable · graphs show the last 60 seconds');
  liveText(document.getElementById('pf-ui'),d.ui&&d.ui.available!==false&&pfNumber(d.ui.now)?'UI queue delay '+d.ui.now.toFixed(1)+' ms · worst observed in the last minute '+d.ui.worst.toFixed(1)+' ms. This measures dispatch delay, not page-load time.':'Waiting for a UI queue reading.');
  var bl=d.blocker||{},windowLabel=seconds.toFixed(2)+'-second measurement window';
  liveText(document.getElementById('pf-blocker'),baseline?'Collecting the first measurement window.':bl.checks?'Checked '+bl.checks.toLocaleString()+' requests during the '+windowLabel+' · '+bl.average+' µs average · '+bl.worst+' µs worst.':'No Shields checks during the '+windowLabel+'.');
  var se=d.session||{},tabCount=(d.tabs||[]).filter(function(t){return !t.ready;}).length;
  liveText(document.getElementById('pf-session'),'Running for '+pfDuration(se.uptimeSeconds||0)+' · '+tabCount+(tabCount===1?' tab in ':' tabs in ')+(se.windows||1)+((se.windows||1)===1?' window':' windows')+(se.startupMs?' · opened in '+(se.startupMs/1000).toFixed(2)+' s':'')+' · '+(se.rules||0).toLocaleString()+' Shields rules.');
  liveText(document.getElementById('pf-mem2'),'Private resident '+pfSizeText(d.memory)+' · private committed '+pfSizeText(d.commit)+' · sum of individual process lifetime peaks '+pfSizeText(d.peak)+'. These peaks did not necessarily happen at the same time.');
  var engines=d.gpuEngines||[];
  liveText(document.getElementById('pf-gpuwork'),d.gpu==null?'Windows GPU counters are unavailable or still warming up.':engines.length?engines.map(function(e){return e.name+' '+pfPctText(e.percent);}).join(' · ')+'. Parallel engines are not added for the headline.':'No GPU engine activity above the display threshold in this sample.');
  pfTabs(d);pfProcesses(d);
  liveText(document.getElementById('pf-foot'),'Sampling about every '+(d.everySeconds||1)+' s; last sample cost '+(d.samplerMs||0).toFixed(1)+' ms. '+(d.overlay?'The Experimental corner readout keeps the sampler active after this page is left.':'Sampling pauses when this page is hidden or left.')+' Sizes switch automatically between B, KB, MB and GB (1 KB = 1,000 bytes; 1 MB = 1,000,000 bytes). Shared renderer figures are shown per process, not allocated to individual tabs. GPU percentages are not additive.');
}
window.__aviaryPerf = function(d){
  PF_LAST=d;
  if(!perfVisible()){return;}
  var key=d.sampledAt||Date.now(),fresh=key!==PF_SAMPLE;PF_SAMPLE=key;pfRender(d,fresh);
};
window.__aviaryPerfNote = function(id,text){PF_NOTES[id]={text:String(text),until:Date.now()+8000};delete PF_PENDING['sleep:'+id];if(PF_LAST&&perfVisible()){pfRender(PF_LAST,false);}};
main.addEventListener('click',function(e){var b=e.target.closest('button[data-perf-tab]');if(b){b.disabled=true;var cmd=b.dataset.perfTab;PF_PENDING[cmd]=Date.now()+8000;post({type:'command',name:'perfTab',arg:cmd});}});
var perfOn=false;
function perfVisible(){var p=document.getElementById('pane-perf');return !!p&&p.classList.contains('on')&&!document.hidden;}
function perfWatch(){var want=perfVisible();if(want!==perfOn){perfOn=want;if(want&&PF_LAST){pfRender(PF_LAST,false);}post({type:'command',name:'perfWatch',arg:want?'on':'off'});}}
document.addEventListener('visibilitychange',function(){storageWatch();perfWatch();});
window.addEventListener('pageshow',function(){storageWatch();perfWatch();});
window.addEventListener('pagehide',function(){ST.on=false;clearTimeout(ST.timer);clearTimeout(ST.timeout);if(perfOn){perfOn=false;post({type:'command',name:'perfWatch',arg:'off'});}});


/* Opened from the app menu's "About Aviary", which used to land you on Get started. */
if (window.__aviarySection){ showPane(window.__aviarySection); }
setTimeout(perfWatch, 0);
setTimeout(storageWatch, 0);
</script>
</body>
</html>
""";
}
