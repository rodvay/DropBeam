using System;
using System.Text;

namespace DropBeam
{
    /// <summary>
    /// Embedded zero-CDN, ultra-fast responsive Mobile Web App (iOS Safari, Android Chrome, iPad, Mac, Linux).
    /// Features: 8 MB File.slice() zero-RAM resumable uploads, live MB/s &amp; ETA, auto-retry on Wi-Fi blips,
    /// folder/bundle ZIP downloads, inline media preview, and HTTP-safe clipboard copy fallback.
    /// </summary>
    internal static class MobileWebUi
    {
        private static byte[] _cachedBytes;

        public static byte[] GetHtmlBytes()
        {
            if (_cachedBytes == null)
                _cachedBytes = Encoding.UTF8.GetBytes(HtmlSource);
            return _cachedBytes;
        }

        private const string HtmlSource = @"<!DOCTYPE html>
<html lang=""en"" data-theme=""dark"">
<head>
<meta charset=""utf-8""/>
<meta name=""viewport"" content=""width=device-width,initial-scale=1,maximum-scale=1,viewport-fit=cover""/>
<title>DropBeam — Instant LAN AirDrop &amp; Clipboard</title>
<style>
:root{
  --bg:#0b0f17;--card:#131b29;--card2:#192336;--bd:#26354f;--txt:#f1f5f9;--mut:#94a3b8;
  --acc:#38bdf8;--good:#34d399;--warn:#fbbf24;--err:#f87171;--vio:#a78bfa;
}
html[data-theme=""light""]{
  --bg:#f1f5f9;--card:#ffffff;--card2:#f8fafc;--bd:#cbd5e1;--txt:#0f172a;--mut:#475569;
  --acc:#0284c7;--good:#059669;--warn:#d97706;--err:#dc2626;--vio:#7c3aed;
}
*{box-sizing:border-box;-webkit-tap-highlight-color:transparent}
body{margin:0;background:var(--bg);color:var(--txt);font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",""PingFang SC"",""Microsoft YaHei"",sans-serif;line-height:1.45;padding-bottom:36px}
.top{position:sticky;top:0;z-index:20;background:var(--card);border-bottom:1px solid var(--bd);padding:11px 14px;display:flex;align-items:center;justify-content:space-between;gap:8px}
.brand{display:flex;align-items:center;gap:9px;min-width:0}
.logo{width:32px;height:32px;border-radius:9px;background:linear-gradient(135deg,var(--acc),var(--good));display:flex;align-items:center;justify-content:center;color:#081018;font-weight:900;font-size:16px;flex-shrink:0}
.btxt{min-width:0}
.btitle{font-weight:800;font-size:15px;display:flex;align-items:center;gap:6px}
.dot{width:8px;height:8px;border-radius:50%;background:var(--good);display:inline-block;box-shadow:0 0 8px var(--good)}
.bsub{font-size:11.5px;color:var(--mut);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.ctrl{display:flex;align-items:center;gap:6px;flex-shrink:0}
.seg{display:flex;background:var(--card2);border:1px solid var(--bd);border-radius:8px;overflow:hidden}
.seg button{background:none;border:0;color:var(--mut);padding:5px 8px;font-size:11.5px;font-weight:700;cursor:pointer}
.seg button.on{background:var(--acc);color:#06121d}
.ibtn{background:var(--card2);border:1px solid var(--bd);color:var(--txt);border-radius:8px;padding:5px 9px;font-size:12px;cursor:pointer;font-weight:700}
.wrap{max-width:760px;margin:0 auto;padding:12px;display:flex;flex-direction:column;gap:12px}
.card{background:var(--card);border:1px solid var(--bd);border-radius:14px;padding:14px}
.chdr{display:flex;align-items:center;justify-content:space-between;gap:8px;margin-bottom:10px}
.ctitle{font-weight:800;font-size:14.5px;display:flex;align-items:center;gap:7px}
.bar{width:4px;height:15px;border-radius:3px;display:inline-block}
.drop{border:2px dashed var(--bd);background:var(--card2);border-radius:12px;padding:18px 12px;text-align:center;transition:.15s}
.drop.drag{border-color:var(--acc);background:rgba(56,189,248,.08)}
.dtitle{font-weight:800;font-size:15px;margin-bottom:4px}
.dsub{font-size:12px;color:var(--mut);margin-bottom:12px}
.btnrow{display:flex;gap:8px;justify-content:center;flex-wrap:wrap}
.btn{border:0;border-radius:10px;padding:10px 14px;font-weight:700;font-size:13.5px;cursor:pointer;display:inline-flex;align-items:center;justify-content:center;gap:6px;text-decoration:none}
.btn-p{background:var(--acc);color:#04131f}
.btn-g{background:var(--good);color:#041a12}
.btn-s{background:var(--card2);color:var(--txt);border:1px solid var(--bd)}
.btn-sm{padding:6px 10px;font-size:12px;border-radius:8px}
.qlist{display:flex;flex-direction:column;gap:8px;margin-top:10px}
.qitem{background:var(--card2);border:1px solid var(--bd);border-radius:10px;padding:10px 12px}
.qtop{display:flex;justify-content:space-between;align-items:center;gap:8px;font-size:13px;font-weight:700}
.qname{word-break:break-all;flex:1}
.qmeta{font-size:11.5px;color:var(--mut);margin-top:3px;display:flex;justify-content:space-between;gap:8px}
.pbar{height:6px;background:rgba(148,163,184,.2);border-radius:4px;overflow:hidden;margin-top:7px}
.pfill{height:100%;background:linear-gradient(90deg,var(--acc),var(--good));width:0%;transition:width .12s}
.empty{text-align:center;color:var(--mut);font-size:12.5px;padding:14px 6px}
.sitem{display:flex;align-items:center;justify-content:space-between;gap:10px;background:var(--card2);border:1px solid var(--bd);border-radius:10px;padding:10px 12px}
.sinfo{min-width:0;flex:1}
.sname{font-weight:700;font-size:13.5px;word-break:break-all}
.smeta{font-size:11.5px;color:var(--mut);margin-top:2px}
.sacts{display:flex;gap:6px;flex-shrink:0}
textarea{width:100%;min-height:76px;background:var(--card2);color:var(--txt);border:1px solid var(--bd);border-radius:10px;padding:10px;font:inherit;font-size:13.5px;resize:vertical}
textarea:focus,input:focus{outline:none;border-color:var(--acc)}
.nitem{background:var(--card2);border:1px solid var(--bd);border-radius:10px;padding:10px 12px}
.nhdr{display:flex;justify-content:space-between;align-items:center;font-size:11.5px;color:var(--mut);margin-bottom:5px}
.ntxt{font-family:ui-monospace,Consolas,monospace;font-size:13px;white-space:pre-wrap;word-break:break-word;margin:0 0 8px 0}
.badge{display:inline-block;padding:2px 7px;border-radius:6px;font-size:11px;font-weight:700}
.b-ok{background:rgba(52,211,153,.16);color:var(--good)}
.b-acc{background:rgba(56,189,248,.16);color:var(--acc)}
.b-wrn{background:rgba(251,191,36,.16);color:var(--warn)}
.modal{position:fixed;inset:0;background:rgba(5,9,16,.88);z-index:50;display:flex;align-items:center;justify-content:center;padding:18px}
.hidden{display:none!important}
.pinbox{background:var(--card);border:1px solid var(--bd);border-radius:16px;padding:22px;width:100%;max-width:340px;text-align:center}
.pininp{width:100%;text-align:center;font-size:26px;font-weight:800;letter-spacing:10px;padding:10px;border-radius:10px;border:1px solid var(--bd);background:var(--card2);color:var(--txt);margin:14px 0}
.toast{position:fixed;bottom:18px;left:50%;transform:translateX(-50%);background:#059669;color:#fff;padding:8px 16px;border-radius:99px;font-size:12.5px;font-weight:700;z-index:80;box-shadow:0 6px 20px rgba(0,0,0,.35)}
.prev-img{max-width:100%;max-height:72vh;border-radius:10px;display:block;margin:0 auto}
</style>
</head>
<body>
<header class=""top"">
  <div class=""brand"">
    <div class=""logo"">⚡</div>
    <div class=""btxt"">
      <div class=""btitle""><span>DropBeam</span><span class=""dot""></span></div>
      <div class=""bsub"" id=""pcSub"">Connecting to PC...</div>
    </div>
  </div>
  <div class=""ctrl"">
    <button type=""button"" class=""ibtn"" id=""themeBtn"">☀️</button>
    <div class=""seg"">
      <button type=""button"" data-l=""en"">EN</button>
      <button type=""button"" data-l=""tr"">TR</button>
      <button type=""button"" data-l=""zh"">中文</button>
    </div>
  </div>
</header>

<main class=""wrap"">
  <!-- 1. UPLOAD TO PC -->
  <section class=""card"">
    <div class=""chdr"">
      <div class=""ctitle""><span class=""bar"" style=""background:var(--acc)""></span><span id=""tSendTitle"">Send to PC</span></div>
      <span class=""badge b-acc"" id=""wakeBadge"">Zero-RAM Stream</span>
    </div>
    <div class=""drop"" id=""dropZone"">
      <div class=""dtitle"" id=""tDropTitle"">Tap to Beam Photos, 4K Videos or Files</div>
      <div class=""dsub"" id=""tDropSub"">Direct Wi-Fi speed · Zero cloud · Auto-resumes on Wi-Fi hiccup</div>
      <div class=""btnrow"">
        <button type=""button"" class=""btn btn-p"" id=""btnPickMedia"">📷 <span id=""tBtnMedia"">Photos &amp; Videos</span></button>
        <button type=""button"" class=""btn btn-g"" id=""btnPickFiles"">📁 <span id=""tBtnFiles"">Browse Files</span></button>
      </div>
      <input type=""file"" id=""inpMedia"" multiple accept=""image/*,video/*"" class=""hidden""/>
      <input type=""file"" id=""inpFiles"" multiple class=""hidden""/>
    </div>
    <div class=""qlist"" id=""uploadList""></div>
  </section>

  <!-- 2. DOWNLOAD FROM PC -->
  <section class=""card"">
    <div class=""chdr"">
      <div class=""ctitle""><span class=""bar"" style=""background:var(--good)""></span><span id=""tRecvTitle"">Shared from PC</span></div>
      <a href=""/api/download-all.zip"" download class=""btn btn-g btn-sm hidden"" id=""btnZipAll"">📦 <span id=""tZipAll"">Download All (ZIP)</span></a>
    </div>
    <div id=""sharedList"" class=""qlist""></div>
  </section>

  <!-- 3. LIVE CLIPBOARD & TEXT -->
  <section class=""card"">
    <div class=""chdr"">
      <div class=""ctitle""><span class=""bar"" style=""background:var(--vio)""></span><span id=""tClipTitle"">Live Clipboard &amp; Text Bridge</span></div>
    </div>
    <textarea id=""clipInput"" placeholder=""Paste 2FA code, link, password, or note to beam to PC...""></textarea>
    <div class=""btnrow"" style=""justify-content:flex-end;margin-top:8px"">
      <button type=""button"" class=""btn btn-s btn-sm"" id=""btnClearTxt"">Clear</button>
      <button type=""button"" class=""btn btn-p btn-sm"" id=""btnSendTxt"">⚡ <span id=""tBtnPushTxt"">Send to PC Clipboard</span></button>
    </div>
    <div id=""notesList"" class=""qlist""></div>
  </section>
</main>

<!-- PIN MODAL -->
<div class=""modal hidden"" id=""pinModal"">
  <div class=""pinbox"">
    <div style=""font-size:28px;margin-bottom:6px"">🔒</div>
    <div style=""font-weight:800;font-size:17px"" id=""tPinTitle"">Enter 4-Digit PC PIN</div>
    <div style=""font-size:12.5px;color:var(--mut);margin-top:4px"" id=""tPinSub"">Scan the QR code on PC for instant entry, or enter the 4-digit PIN shown under the QR code:</div>
    <input type=""tel"" maxlength=""6"" class=""pininp"" id=""pinInput"" placeholder=""••••"" autocomplete=""off""/>
    <div style=""color:var(--err);font-size:12px;min-height:18px;margin-bottom:6px"" id=""pinErr""></div>
    <button type=""button"" class=""btn btn-p"" style=""width:100%"" id=""btnPinSubmit"">Unlock</button>
  </div>
</div>

<!-- IMAGE PREVIEW MODAL -->
<div class=""modal hidden"" id=""prevModal"">
  <div style=""max-width:94vw;text-align:center"">
    <img id=""prevImg"" class=""prev-img"" alt=""preview""/>
    <div style=""margin-top:12px"">
      <button type=""button"" class=""btn btn-s"" id=""btnClosePrev"">✕ Close</button>
    </div>
  </div>
</div>

<div class=""toast hidden"" id=""toast""></div>

<script>
(function(){
  var lang = (function(){
    var q = new URLSearchParams(location.search).get('lang') || localStorage.getItem('db_lang') || navigator.language || 'en';
    q = q.toLowerCase();
    if(q.indexOf('tr')===0) return 'tr';
    if(q.indexOf('zh')===0) return 'zh';
    return 'en';
  })();
  var theme = localStorage.getItem('db_theme') || 'dark';
  var pcName = 'PC';
  var defaultChunk = 8 * 1024 * 1024;
  var lastSharedSig = '';
  var lastNotesSig = '';
  var wakeLockObj = null;

  function T(en,tr,zh){ return lang==='tr'?tr:(lang==='zh'?zh:en); }
  function esc(s){ return String(s||'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/""/g,'&quot;'); }
  function fmtBytes(b){
    b = Number(b)||0;
    if(b<1024) return b+' B';
    if(b<1048576) return (b/1024).toFixed(1)+' KB';
    if(b<1073741824) return (b/1048576).toFixed(2)+' MB';
    return (b/1073741824).toFixed(2)+' GB';
  }

  function showToast(msg, isErr){
    var el = document.getElementById('toast');
    el.textContent = msg;
    el.style.background = isErr ? '#dc2626' : '#059669';
    el.classList.remove('hidden');
    clearTimeout(el._t);
    el._t = setTimeout(function(){ el.classList.add('hidden'); }, 2200);
  }

  // Works on plain HTTP LAN IPs (192.168.x.x) where navigator.clipboard is restricted!
  function copyTextSafe(text){
    if(navigator.clipboard && window.isSecureContext){
      navigator.clipboard.writeText(text).then(function(){
        showToast(T('Copied!','Kopyalandı!','已复制！'));
      }).catch(function(){ fallbackCopy(text); });
    } else {
      fallbackCopy(text);
    }
  }
  function fallbackCopy(text){
    var ta = document.createElement('textarea');
    ta.value = text;
    ta.setAttribute('readonly', '');
    ta.style.position = 'fixed';
    ta.style.top = '-9999px';
    document.body.appendChild(ta);
    ta.focus();
    ta.select();
    ta.setSelectionRange(0, text.length);
    var ok = false;
    try { ok = document.execCommand('copy'); } catch(e){}
    document.body.removeChild(ta);
    showToast(ok ? T('Copied!','Kopyalandı!','已复制！') : T('Select text manually','Metni seçip kopyalayın','请长按文本复制'), !ok);
  }

  function applyChrome(){
    document.documentElement.setAttribute('data-theme', theme);
    document.getElementById('themeBtn').textContent = theme==='dark' ? '☀️' : '🌙';
    var btns = document.querySelectorAll('[data-l]');
    for(var i=0;i<btns.length;i++) btns[i].classList.toggle('on', btns[i].getAttribute('data-l')===lang);

    document.getElementById('pcSub').textContent = T('Connected to ','Bağlı bilgisayar: ','已直连电脑：') + pcName + ' · LAN Direct';
    document.getElementById('tSendTitle').textContent = T('Send to PC','Bilgisayara Gönder','发送到电脑');
    document.getElementById('wakeBadge').textContent = T('Zero-RAM Stream','Sıfır-RAM Akış','零内存分片续传');
    document.getElementById('tDropTitle').textContent = T('Tap or Drop Photos, 4K Videos & Files','Fotoğraf, 4K Video veya Dosya Gönder','点击选择相册原图、4K 视频或任意文件');
    document.getElementById('tDropSub').textContent = T('Full local Wi-Fi speed · Zero cloud · Auto-resumes if Wi-Fi blips','Tam yerel Wi-Fi hızı · Bulutsuz · Kopmada kaldığı yerden devam eder','跑满局域网 Wi-Fi 带宽 · 不经云端 · 网络波动自动断点续传');
    document.getElementById('tBtnMedia').textContent = T('Photos & Videos','Fotoğraf & Video','相册照片 / 视频');
    document.getElementById('tBtnFiles').textContent = T('Browse Files','Dosya Seç','选择任意文件');
    document.getElementById('tRecvTitle').textContent = T('Shared from PC','Bilgisayardan Paylaşılanlar','电脑分享的文件');
    document.getElementById('tZipAll').textContent = T('Download All (ZIP)','Tümünü İndir (ZIP)','一键打包下载 (ZIP)');
    document.getElementById('tClipTitle').textContent = T('Live Clipboard & Text Bridge','Canlı Pano & Metin Köprüsü','实时剪贴板与文本互传');
    document.getElementById('clipInput').placeholder = T('Paste 2FA code, URL, or note to send instantly to PC...','2FA kodu, link veya not yapıştırıp anında PC panosuna gönderin...','粘贴验证码、链接或文本，一键直达电脑剪贴板...');
    document.getElementById('btnClearTxt').textContent = T('Clear','Temizle','清空');
    document.getElementById('tBtnPushTxt').textContent = T('Send to PC Clipboard','PC Panosuna Gönder','发送到电脑剪贴板');
    document.getElementById('tPinTitle').textContent = T('Enter 4-Digit PC PIN','4 Haneli PC PIN Kodu','输入电脑端 4 位 PIN 码');
    document.getElementById('tPinSub').textContent = T('Scan the QR code on PC for instant entry, or enter the PIN shown below the QR code:','Anında giriş için PC ekranındaki QR kodu okutun veya QR altındaki PIN kodunu girin:','直接用相机扫电脑二维码可免密秒进，或输入二维码下方的 4 位 PIN：');
    document.getElementById('btnPinSubmit').textContent = T('Unlock Session','Kilidi Aç','验证并连接');
    lastSharedSig = ''; lastNotesSig = '';
    pollState();
  }

  document.getElementById('themeBtn').onclick = function(){
    theme = theme==='dark' ? 'light' : 'dark';
    localStorage.setItem('db_theme', theme);
    applyChrome();
  };
  var lbtns = document.querySelectorAll('[data-l]');
  for(var i=0;i<lbtns.length;i++){
    lbtns[i].onclick = function(){
      lang = this.getAttribute('data-l');
      localStorage.setItem('db_lang', lang);
      applyChrome();
    };
  }

  // PIN Handling
  function submitPin(){
    var pin = document.getElementById('pinInput').value.trim();
    if(!pin) return;
    fetch('/api/auth', {
      method:'POST',
      headers:{'Content-Type':'application/json'},
      body:JSON.stringify({pin:pin})
    }).then(function(r){ return r.json().then(function(d){ return {s:r.status,d:d}; }); })
    .then(function(res){
      if(res.d && res.d.ok){
        document.getElementById('pinModal').classList.add('hidden');
        document.getElementById('pinErr').textContent = '';
        pollState();
      } else {
        document.getElementById('pinErr').textContent = res.s===429 ? T('Too many attempts. Wait 60s.','Çok fazla deneme. 60 sn bekleyin.','尝试过多，请等待 60 秒') : T('Wrong PIN code','Hatalı PIN kodu','PIN 码错误，请重试');
      }
    }).catch(function(){});
  }
  document.getElementById('btnPinSubmit').onclick = submitPin;
  document.getElementById('pinInput').onkeydown = function(e){ if(e.key==='Enter') submitPin(); };

  // State Polling
  function pollState(){
    fetch('/api/state', {cache:'no-store'})
      .then(function(r){
        if(r.status===401){
          document.getElementById('pinModal').classList.remove('hidden');
          return null;
        }
        document.getElementById('pinModal').classList.add('hidden');
        return r.json();
      })
      .then(function(d){
        if(!d || !d.ok) return;
        if(d.pcName && d.pcName !== pcName){
          pcName = d.pcName;
          document.getElementById('pcSub').textContent = T('Connected to ','Bağlı bilgisayar: ','已直连电脑：') + pcName + ' · LAN Direct';
        }
        if(d.chunkSize) defaultChunk = d.chunkSize;
        renderShared(d.shared || []);
        renderNotes(d.notes || []);
      }).catch(function(){});
  }

  function renderShared(items){
    var sig = JSON.stringify(items) + '|' + lang;
    if(sig === lastSharedSig) return;
    lastSharedSig = sig;

    var zipBtn = document.getElementById('btnZipAll');
    if(items.length >= 2 || (items.length === 1 && items[0].isFolder)) zipBtn.classList.remove('hidden');
    else zipBtn.classList.add('hidden');

    var box = document.getElementById('sharedList');
    if(!items.length){
      box.innerHTML = '<div class=""empty"">' + esc(T('Drag files or folders onto DropBeam on your PC to download them here instantly.','PC\'de DropBeam penceresine dosya/klasör sürükleyin, anında burada belirecektir.','在电脑端将文件或文件夹拖入 DropBeam 窗口，手机即可在此秒级下载。')) + '</div>';
      return;
    }
    var html = '';
    for(var i=0;i<items.length;i++){
      var it = items[i];
      var icon = it.isFolder ? '📁' : (it.mime.indexOf('image/')===0 ? '🖼️' : (it.mime.indexOf('video/')===0 ? '🎬' : '📄'));
      var sub = it.isFolder ? (fmtBytes(it.size) + ' · ' + it.files + ' ' + T('files (ZIP stream)','dosya (ZIP akışı)','个文件 (ZIP直传)')) : fmtBytes(it.size);
      var dlUrl = '/api/download/' + encodeURIComponent(it.id);
      var prevBtn = (!it.isFolder && it.mime.indexOf('image/')===0)
        ? '<button type=""button"" class=""btn btn-s btn-sm"" data-prev=""' + esc(dlUrl + '?inline=1') + '"">' + esc(T('View','Gör','预览')) + '</button>'
        : '';
      html += '<div class=""sitem"">' +
        '<div class=""sinfo""><div class=""sname"">' + icon + ' ' + esc(it.name) + '</div><div class=""smeta"">' + esc(sub) + '</div></div>' +
        '<div class=""sacts"">' + prevBtn + '<a class=""btn btn-g btn-sm"" download href=""' + esc(dlUrl) + '"">⬇ ' + esc(T('Save','İndir','下载')) + '</a></div>' +
      '</div>';
    }
    box.innerHTML = html;
    var pbtns = box.querySelectorAll('[data-prev]');
    for(var j=0;j<pbtns.length;j++){
      pbtns[j].onclick = function(){
        document.getElementById('prevImg').src = this.getAttribute('data-prev');
        document.getElementById('prevModal').classList.remove('hidden');
      };
    }
  }

  document.getElementById('btnClosePrev').onclick = function(){
    document.getElementById('prevModal').classList.add('hidden');
    document.getElementById('prevImg').src = '';
  };

  function renderNotes(notes){
    var sig = JSON.stringify(notes) + '|' + lang;
    if(sig === lastNotesSig) return;
    lastNotesSig = sig;
    var box = document.getElementById('notesList');
    if(!notes.length){
      box.innerHTML = '';
      return;
    }
    var html = '';
    for(var i=0;i<notes.length;i++){
      var n = notes[i];
      var dirLbl = n.dir==='pc2phone' ? ('💻 ' + n.sender + ' → 📱') : ('📱 ' + n.sender + ' → 💻');
      var isUrl = /^https?:\/\/\S+$/i.test(n.text.trim());
      var openLink = isUrl ? '<a class=""btn btn-s btn-sm"" target=""_blank"" rel=""noopener"" href=""' + esc(n.text.trim()) + '"">🔗 ' + esc(T('Open','Aç','打开')) + '</a>' : '';
      html += '<div class=""nitem"">' +
        '<div class=""nhdr""><span>' + esc(dirLbl) + '</span><span>' + esc(n.time) + '</span></div>' +
        '<pre class=""ntxt"">' + esc(n.text) + '</pre>' +
        '<div class=""btnrow"" style=""justify-content:flex-end"">' + openLink +
          '<button type=""button"" class=""btn btn-g btn-sm"" data-copy=""' + i + '"">📋 ' + esc(T('Copy','Kopyala','复制')) + '</button>' +
        '</div>' +
      '</div>';
    }
    box.innerHTML = html;
    var cbtns = box.querySelectorAll('[data-copy]');
    for(var k=0;k<cbtns.length;k++){
      cbtns[k].onclick = function(){
        var idx = Number(this.getAttribute('data-copy'));
        if(notes[idx]) copyTextSafe(notes[idx].text);
      };
    }
  }

  document.getElementById('btnClearTxt').onclick = function(){ document.getElementById('clipInput').value = ''; };
  document.getElementById('btnSendTxt').onclick = function(){
    var val = document.getElementById('clipInput').value;
    if(!val || !val.trim()) return;
    fetch('/api/text', {
      method:'POST',
      headers:{'Content-Type':'application/json'},
      body:JSON.stringify({text:val})
    }).then(function(r){ return r.json(); }).then(function(d){
      if(d && d.ok){
        document.getElementById('clipInput').value = '';
        showToast(T('Sent to PC!','PC\'ye gönderildi!','已发送至电脑！'));
        pollState();
      }
    }).catch(function(){ showToast(T('Send failed','Gönderilemedi','发送失败'), true); });
  };

  // Resumable Zero-RAM Upload Engine
  var uploadQueue = [];
  var uploadingNow = false;

  async function acquireWakeLock(){
    try {
      if(navigator.wakeLock && !wakeLockObj) wakeLockObj = await navigator.wakeLock.request('screen');
    } catch(e){}
  }
  function releaseWakeLock(){
    try { if(wakeLockObj){ wakeLockObj.release(); wakeLockObj = null; } } catch(e){}
  }

  function enqueueFiles(fileList){
    if(!fileList || !fileList.length) return;
    for(var i=0;i<fileList.length;i++){
      var f = fileList[i];
      var row = document.createElement('div');
      row.className = 'qitem';
      row.innerHTML = '<div class=""qtop""><span class=""qname"">' + esc(f.name) + '</span><button type=""button"" class=""btn btn-s btn-sm qcancel"">✕</button></div>' +
        '<div class=""qmeta""><span class=""qstat"">' + esc(T('Queued','Sırada','排队等待中')) + ' · ' + fmtBytes(f.size) + '</span><span class=""qspd""></span></div>' +
        '<div class=""pbar""><div class=""pfill""></div></div>';
      document.getElementById('uploadList').prepend(row);
      var task = { file:f, row:row, cancelled:false, uid:'' };
      (function(t){
        t.row.querySelector('.qcancel').onclick = function(){
          t.cancelled = true;
          if(t.xhr) try{ t.xhr.abort(); }catch(e){}
          if(t.uid) fetch('/api/upload/cancel?uid=' + encodeURIComponent(t.uid), {method:'POST'}).catch(function(){});
          t.row.querySelector('.qstat').textContent = T('Cancelled','İptal edildi','已取消');
          t.row.querySelector('.pfill').style.background = 'var(--err)';
        };
      })(task);
      uploadQueue.push(task);
    }
    if(!uploadingNow) processQueue();
  }

  async function processQueue(){
    uploadingNow = true;
    await acquireWakeLock();
    while(uploadQueue.length > 0){
      var task = uploadQueue.shift();
      if(!task.cancelled) await uploadSingleTask(task);
    }
    releaseWakeLock();
    uploadingNow = false;
  }

  function sendChunkXhr(task, uid, offset, blob, onProgress){
    return new Promise(function(resolve, reject){
      var xhr = new XMLHttpRequest();
      task.xhr = xhr;
      xhr.open('PUT', '/api/upload/chunk?uid=' + encodeURIComponent(uid) + '&offset=' + offset, true);
      xhr.setRequestHeader('Content-Type', 'application/octet-stream');
      xhr.upload.onprogress = function(ev){
        if(ev.lengthComputable) onProgress(offset + ev.loaded);
      };
      xhr.onload = function(){
        if(xhr.status === 200) resolve(true);
        else reject(new Error('HTTP ' + xhr.status));
      };
      xhr.onerror = function(){ reject(new Error('Network error')); };
      xhr.onabort = function(){ reject(new Error('Aborted')); };
      xhr.send(blob);
    });
  }

  async function uploadSingleTask(task){
    var f = task.file;
    var statEl = task.row.querySelector('.qstat');
    var spdEl = task.row.querySelector('.qspd');
    var fillEl = task.row.querySelector('.pfill');
    var cancelBtn = task.row.querySelector('.qcancel');

    try {
      statEl.textContent = T('Initializing...','Başlatılıyor...','正在初始化...');
      var initRes = await fetch('/api/upload/init', {
        method:'POST',
        headers:{'Content-Type':'application/json'},
        body:JSON.stringify({ name:f.name, size:f.size, lastModified:f.lastModified||0 })
      });
      var initData = await initRes.json();
      if(!initRes.ok || !initData.ok) throw new Error(initData.error || ('HTTP ' + initRes.status));

      var uid = initData.uid;
      task.uid = uid;
      var chunkSize = initData.chunkSize || defaultChunk;
      var offset = initData.offset || 0;
      var t0 = performance.now();
      var baseBytes = offset;

      while(offset < f.size){
        if(task.cancelled) return;
        var end = Math.min(f.size, offset + chunkSize);
        var slice = f.slice(offset, end);

        var sentOk = false;
        for(var attempt = 0; attempt < 5 && !sentOk && !task.cancelled; attempt++){
          try {
            if(attempt > 0){
              statEl.textContent = T('Wi-Fi blip — auto-resuming...','Bağlantı koptu — devam ediliyor...','网络波动，正在自动续传...');
              await new Promise(function(r){ setTimeout(r, 900 * attempt); });
            }
            await sendChunkXhr(task, uid, offset, slice, function(currBytes){
              var pct = f.size > 0 ? Math.min(100, (currBytes * 100 / f.size)) : 100;
              fillEl.style.width = pct.toFixed(1) + '%';
              var dt = Math.max(0.15, (performance.now() - t0) / 1000);
              var bps = Math.max(0, currBytes - baseBytes) / dt;
              var mbps = (bps / 1048576).toFixed(1) + ' MB/s';
              var remSec = bps > 1024 ? Math.ceil((f.size - currBytes) / bps) : 0;
              statEl.textContent = pct.toFixed(1) + '% · ' + fmtBytes(currBytes) + ' / ' + fmtBytes(f.size);
              spdEl.textContent = mbps + (remSec > 0 ? (' · ' + remSec + 's') : '');
            });
            sentOk = true;
          } catch(chunkErr){
            if(task.cancelled) return;
            if(attempt === 4) throw chunkErr;
          }
        }
        offset = end;
      }

      var finRes = await fetch('/api/upload/finish?uid=' + encodeURIComponent(uid), {method:'POST'});
      var finData = await finRes.json();
      if(!finRes.ok || !finData.ok) throw new Error(finData.error || 'Finalize error');

      fillEl.style.width = '100%';
      cancelBtn.classList.add('hidden');
      statEl.innerHTML = '<span style=""color:var(--good)"">✓ ' + esc(T('Saved on PC','PC\'ye kaydedildi','已存入电脑')) + '</span> · ' + fmtBytes(f.size);
      spdEl.textContent = finData.sha256 ? ('SHA ' + finData.sha256.substring(0,8)) : '';
    } catch(err){
      if(task.cancelled) return;
      fillEl.style.background = 'var(--err)';
      statEl.innerHTML = '<span style=""color:var(--err)"">✕ ' + esc(err.message || 'Failed') + '</span>';
    }
  }

  document.getElementById('btnPickMedia').onclick = function(){ document.getElementById('inpMedia').click(); };
  document.getElementById('btnPickFiles').onclick = function(){ document.getElementById('inpFiles').click(); };
  document.getElementById('inpMedia').onchange = function(){ enqueueFiles(this.files); this.value=''; };
  document.getElementById('inpFiles').onchange = function(){ enqueueFiles(this.files); this.value=''; };

  var dz = document.getElementById('dropZone');
  dz.ondragover = function(e){ e.preventDefault(); dz.classList.add('drag'); };
  dz.ondragleave = function(){ dz.classList.remove('drag'); };
  dz.ondrop = function(e){
    e.preventDefault();
    dz.classList.remove('drag');
    if(e.dataTransfer && e.dataTransfer.files) enqueueFiles(e.dataTransfer.files);
  };

  applyChrome();
  setInterval(pollState, 1600);
})();
</script>
</body>
</html>";
    }
}
