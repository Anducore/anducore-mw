using System.Net;
using System.Net.Sockets;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MediaWorks.App.Web;

/// <summary>
/// Companheiro web leve: Kestrel na LAN (opt-in, só leitura) para consultar o
/// catálogo pelo celular/navegador — volumes → pastas → thumbs, busca por nome.
/// </summary>
public sealed class WebCompanionService : IAsyncDisposable
{
    private WebApplication? _app;

    public int Port { get; set; } = 8765;
    public bool Running => _app is not null;
    public string? Url { get; private set; }

    public async Task<string> StartAsync(CatalogService catalog,
        CancellationToken ct = default)
    {
        if (_app is not null) return Url!;
        if (catalog.Options is null) throw new InvalidOperationException("sem catálogo");
        var options = catalog.Options;

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://0.0.0.0:{Port}");
        var app = builder.Build();

        app.MapGet("/", () => Results.Content(Html, "text/html; charset=utf-8"));

        app.MapGet("/api/volumes", async () =>
        {
            var vols = await catalog.GetVolumesAsync();
            return Results.Json(vols.Select(v => new
            { v.Id, v.Label, kind = v.Kind.ToString(), v.IsOnline, v.RootPath }));
        });

        app.MapGet("/api/folders", async (long volume, long? parent) =>
        {
            await using var ctx = CatalogContextFactory.Create(options);
            var q = ctx.Folders.AsNoTracking().Where(f => f.VolumeId == volume);
            q = parent is null
                ? q.Where(f => f.ParentFolderId == null)
                : q.Where(f => f.ParentFolderId == parent);
            var rows = await q.OrderBy(f => f.Name)
                .Select(f => new { f.Id, f.Name, f.ParentFolderId })
                .ToListAsync();
            return Results.Json(rows);
        });

        app.MapGet("/api/files", async (long? folder, string? q,
            int skip = 0, int take = 120) =>
        {
            take = Math.Clamp(take <= 0 ? 120 : take, 1, 500);
            await using var ctx = CatalogContextFactory.Create(options);
            var fq = ctx.Files.AsNoTracking().AsQueryable();
            fq = folder is not null
                ? fq.Where(f => f.FolderId == folder)
                : fq;
            if (!string.IsNullOrWhiteSpace(q))
                fq = fq.Where(f => f.Name.Contains(q));
            var rows = await fq.OrderBy(f => f.Name)
                .Skip(Math.Max(0, skip)).Take(take)
                .Select(f => new
                {
                    f.Id, f.Name, f.Extension, f.Rating, f.Flag,
                    f.ColorLabel, f.Width, f.Height,
                    hasThumb = f.Thumbnail != null
                })
                .ToListAsync();
            return Results.Json(rows);
        });

        app.MapGet("/api/count", async (long? folder) =>
        {
            await using var ctx = CatalogContextFactory.Create(options);
            var n = folder is null
                ? await ctx.Files.CountAsync()
                : await ctx.Files.CountAsync(f => f.FolderId == folder);
            return Results.Json(new { count = n });
        });

        app.MapGet("/thumb/{id:long}", async (long id) =>
        {
            await using var ctx = CatalogContextFactory.Create(options);
            var t = await ctx.Thumbnails.AsNoTracking()
                .Where(x => x.FileItemId == id)
                .Select(x => new { x.Data, x.MimeType })
                .FirstOrDefaultAsync();
            return t is null
                ? Results.NotFound()
                : Results.Bytes(t.Data, t.MimeType);
        });

        _app = app;
        await app.StartAsync(ct);
        Url = $"http://{LocalIp()}:{Port}";
        return Url;
    }

    public async Task StopAsync()
    {
        if (_app is null) return;
        try { await _app.StopAsync(); await _app.DisposeAsync(); }
        catch { }
        _app = null;
        Url = null;
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private static string LocalIp()
    {
        try
        {
            return Dns.GetHostAddresses(Dns.GetHostName())
                .First(a => a.AddressFamily == AddressFamily.InterNetwork
                    && !IPAddress.IsLoopback(a)).ToString();
        }
        catch { return "127.0.0.1"; }
    }

    private const string Html = """
<!doctype html><html lang="pt-BR"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>MediaWorks</title><style>
*{box-sizing:border-box;margin:0}body{background:#171717;color:#ddd;
font:14px/1.4 'Segoe UI',sans-serif;display:flex;height:100vh;overflow:hidden}
#side{width:230px;min-width:230px;background:#1e1e1e;overflow-y:auto;padding:8px}
#side h2{font-size:12px;color:#888;margin:10px 0 4px;text-transform:uppercase}
.vol{font-weight:600;padding:6px 4px;cursor:pointer;border-radius:4px}
.vol:hover{background:#2a2a2a}.fol{padding:4px 4px 4px 18px;cursor:pointer;
border-radius:4px;color:#bbb;font-size:13px}.fol:hover,.fol.on{background:#333;color:#fff}
#main{flex:1;display:flex;flex-direction:column}
#top{padding:10px;display:flex;gap:8px;background:#1e1e1e}
#q{flex:1;background:#2a2a2a;border:1px solid #3a3a3a;border-radius:6px;
padding:8px 12px;color:#eee;outline:none}
#grid{flex:1;overflow-y:auto;display:grid;gap:10px;padding:12px;
grid-template-columns:repeat(auto-fill,minmax(150px,1fr));align-content:start}
.card{background:#222;border-radius:8px;padding:8px;cursor:pointer}
.card img{width:100%;aspect-ratio:1;object-fit:contain;background:#111;border-radius:6px}
.card .nm{font-size:11px;color:#aaa;margin-top:6px;overflow:hidden;
text-overflow:ellipsis;white-space:nowrap}
#status{padding:6px 12px;font-size:12px;color:#777;background:#1a1a1a}
#big{position:fixed;inset:0;background:#000d;display:none;align-items:center;
justify-content:center;flex-direction:column;z-index:9}
#big img{max-width:92vw;max-height:80vh;object-fit:contain}
#big .meta{color:#ccc;padding:12px;font-size:13px;text-align:center}
#big .x{position:absolute;top:14px;right:20px;font-size:28px;color:#fff;cursor:pointer}
</style></head><body>
<div id="side"><h2>Volumes</h2><div id="vols"></div></div>
<div id="main"><div id="top"><input id="q" placeholder="Buscar por nome… (enter)"></div>
<div id="grid"></div><div id="status">…</div></div>
<div id="big"><span class="x" onclick="big.style.display='none'">✕</span>
<img id="bigimg"><div class="meta" id="bigmeta"></div></div>
<script>
const $=id=>document.getElementById(id);let folder=null,skip=0,q='',loading=false;
const grid=$('grid'),status=$('status'),big=$('big');
async function j(u){const r=await fetch(u);return r.json();}
async function vols(){
 const vs=await j('/api/volumes');
 $('vols').innerHTML='';
 for(const v of vs){
   const d=document.createElement('div');d.className='vol';
   d.textContent=(v.isOnline?'● ':'○ ')+v.label;
   d.onclick=()=>loadFolders(v.id,d);$('vols').appendChild(d);
 }
 const c=await j('/api/count');status.textContent=c.count.toLocaleString('pt-BR')+' itens no catálogo';
 loadFiles();
}
async function loadFolders(vid,el){
 document.querySelectorAll('.fol,.vol').forEach(x=>x.classList.remove('on'));
 el.classList.add('on');
 const fs=await j('/api/folders?volume='+vid);
 const old=el.parentNode.querySelectorAll('.fol');old.forEach(x=>x.remove());
 for(const f of fs){
   const d=document.createElement('div');d.className='fol';d.textContent=f.name;
   d.onclick=e=>{e.stopPropagation();folder=f.id;skip=0;loadFiles();
     document.querySelectorAll('.fol').forEach(x=>x.classList.remove('on'));
     d.classList.add('on');};
   el.after(d);
 }
 folder=null;skip=0;
}
async function loadFiles(more){
 if(loading)return;loading=true;
 if(!more){skip=0;grid.innerHTML='';}
 const u=`/api/files?skip=${skip}&take=120`+(folder?`&folder=${folder}`:'')+(q?`&q=${encodeURIComponent(q)}`:'');
 const fs=await j(u);skip+=fs.length;
 for(const f of fs){
   const c=document.createElement('div');c.className='card';
   c.innerHTML=(f.hasThumb?`<img loading="lazy" src="/thumb/${f.id}">`:`<img>`)
     +`<div class="nm">${f.name}</div>`;
   c.onclick=()=>{bigimg.src=f.hasThumb?`/thumb/${f.id}`:'';
     bigmeta.textContent=`${f.name} — ${f.width||'?'}×${f.height||'?'} — ★${f.rating}`;
     big.style.display='flex';};
   grid.appendChild(c);
 }
 status.textContent=`${grid.children.length} exibidos`+(fs.length?' · role para mais':'');
 loading=false;
}
grid.onscroll=()=>{if(grid.scrollTop+grid.clientHeight>grid.scrollHeight-400)loadFiles(true);};
$('q').onkeydown=e=>{if(e.key==='Enter'){q=e.target.value.trim();loadFiles();}};
vols();
</script></body></html>
""";
}
