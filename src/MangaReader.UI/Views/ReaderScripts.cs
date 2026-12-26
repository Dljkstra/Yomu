namespace MangaReader.UI.Views;

/// <summary>
/// CSS y JS que la vista del lector de libros (WebView2) inyecta en el HTML de cada
/// capitulo para habilitar resaltados, notas y citas. El motor <c>EpubReaderEngine</c>
/// permanece solo-contenido: este "chrome" se añade en la capa de vista.
///
/// El JS expone funciones globales que el code-behind llama via ExecuteScriptAsync:
///   window.applyAnnotations(json)  -> pinta los resaltados guardados
///   window.clearMarks()            -> quita los <mark> actuales
///   window.scrollToAnnotation(id)  -> hace scroll hasta un resaltado
///   window.clearSelection()        -> deselecciona el texto
/// y envia mensajes al host (window.chrome.webview.postMessage):
///   { type:'selection', empty, text, locator }  al seleccionar texto
///   { type:'annotate-click', id }               al pulsar un resaltado
/// </summary>
public static class ReaderScripts
{
    public const string HighlightCss = """
        <style id="reader-annotations-css">
          mark[data-ann-id] {
            padding: 0;
            border-radius: 2px;
            cursor: pointer;
            -webkit-box-decoration-break: clone;
            box-decoration-break: clone;
          }
          .hl-yellow { background-color: rgba(255, 235, 59, 0.55); }
          .hl-green  { background-color: rgba(129, 199, 132, 0.50); }
          .hl-blue   { background-color: rgba(100, 181, 246, 0.50); }
          .hl-pink   { background-color: rgba(244, 143, 177, 0.50); }
          .hl-yellow { color: inherit; }
          .hl-note {
            background-color: rgba(255, 193, 7, 0.14);
            border-bottom: 2px dotted rgba(191, 128, 0, 0.90);
            color: inherit;
          }
          .tts-speaking {
            background-color: rgba(0, 120, 212, 0.22) !important;
            border-left: 3px solid #0078d4 !important;
            padding-left: 6px !important;
            border-radius: 4px;
            transition: background-color 0.2s ease;
          }
        </style>
        """;

    public const string ReaderJs = """
        <script id="reader-annotations-js">
        (function () {
          if (window.__readerAnnReady) { return; }
          window.__readerAnnReady = true;

          var BLOCK_SELECTOR = 'p,li,h1,h2,h3,h4,h5,h6,blockquote,pre,td,th,figcaption';

          function post(msg) {
            try { window.chrome.webview.postMessage(msg); } catch (e) {}
          }

          function blockText(el) { return el.textContent || ''; }

          function leafBlocks() {
            var all = Array.prototype.slice.call(document.querySelectorAll(BLOCK_SELECTOR));
            return all.filter(function (el) {
              if (!(el.textContent || '').trim()) { return false; }
              for (var i = 0; i < all.length; i++) {
                if (all[i] !== el && el.contains(all[i])) { return false; }
              }
              return true;
            });
          }

          function tagBlocks() {
            var blocks = leafBlocks();
            for (var i = 0; i < blocks.length; i++) { blocks[i].setAttribute('data-pidx', String(i)); }
            return blocks;
          }

          function rangeLen(r) { try { return r.toString().length; } catch (e) { return 0; } }

          function blockLength(block) {
            var r = document.createRange();
            r.selectNodeContents(block);
            return rangeLen(r);
          }

          function offsetInBlock(block, node, offset) {
            var r = document.createRange();
            try { r.setStart(block, 0); r.setEnd(node, offset); return rangeLen(r); }
            catch (e) { return 0; }
          }

          function computeSelection() {
            var sel = window.getSelection();
            if (!sel || sel.isCollapsed || sel.rangeCount === 0) { post({ type: 'selection', empty: true }); return; }
            var text = sel.toString();
            if (!text || !text.trim()) { post({ type: 'selection', empty: true }); return; }

            var range = sel.getRangeAt(0);
            var sNode = range.startContainer, sOff = range.startOffset;
            var eNode = range.endContainer, eOff = range.endOffset;
            var blocks = leafBlocks();
            var parts = [];

            for (var i = 0; i < blocks.length; i++) {
              var b = blocks[i];
              if (!range.intersectsNode(b)) { continue; }
              var bLen = blockLength(b);
              var s, e;
              var hasStart = b.contains(sNode);
              var hasEnd = b.contains(eNode);
              if (hasStart && hasEnd) { s = offsetInBlock(b, sNode, sOff); e = offsetInBlock(b, eNode, eOff); }
              else if (hasStart) { s = offsetInBlock(b, sNode, sOff); e = bLen; }
              else if (hasEnd) { s = 0; e = offsetInBlock(b, eNode, eOff); }
              else { s = 0; e = bLen; }
              if (e > s) { parts.push({ pidx: i, start: s, end: e, t: blockText(b).substring(s, e) }); }
            }

            if (parts.length === 0) { post({ type: 'selection', empty: true }); return; }

            var firstEl = blocks[parts[0].pidx];
            var lastIdx = parts[parts.length - 1].pidx;
            var lastEl = blocks[lastIdx];
            var firstText = blockText(firstEl);
            var lastText = blockText(lastEl);
            var lastStart = parts[parts.length - 1].start;
            var lastEnd = parts[parts.length - 1].end;
            var prefix = firstText.substring(Math.max(0, parts[0].start - 32), parts[0].start);
            var suffix = lastText.substring(lastEnd, Math.min(lastText.length, lastEnd + 32));

            post({
              type: 'selection',
              empty: false,
              text: text,
              locator: { blocks: parts, text: text, prefix: prefix, suffix: suffix }
            });
          }

          function clearMarks() {
            var marks = document.querySelectorAll('mark[data-ann-id]');
            for (var i = 0; i < marks.length; i++) {
              var m = marks[i];
              var parent = m.parentNode;
              if (!parent) { continue; }
              while (m.firstChild) { parent.insertBefore(m.firstChild, m); }
              parent.removeChild(m);
              parent.normalize();
            }
          }

          function wrapBlockRange(block, start, end, id, cls) {
            var walker = document.createTreeWalker(block, NodeFilter.SHOW_TEXT, null);
            var pos = 0, node, toWrap = [];
            while ((node = walker.nextNode())) {
              var len = node.nodeValue.length;
              var nodeStart = pos, nodeEnd = pos + len;
              pos = nodeEnd;
              if (nodeEnd <= start || nodeStart >= end) { continue; }
              var s = Math.max(0, start - nodeStart);
              var e = Math.min(len, end - nodeStart);
              if (e > s) { toWrap.push({ node: node, s: s, e: e }); }
            }
            for (var i = toWrap.length - 1; i >= 0; i--) {
              var w = toWrap[i];
              var r = document.createRange();
              r.setStart(w.node, w.s);
              r.setEnd(w.node, w.e);
              var mark = document.createElement('mark');
              mark.setAttribute('data-ann-id', id);
              mark.className = cls;
              try { r.surroundContents(mark); }
              catch (err) { var frag = r.extractContents(); mark.appendChild(frag); r.insertNode(mark); }
            }
          }

          window.applyAnnotations = function (data) {
            var list;
            try { list = (typeof data === 'string') ? JSON.parse(data) : data; } catch (e) { return; }
            clearMarks();
            var blocks = tagBlocks();
            (list || []).forEach(function (a) {
              if (!a.locator) { return; }
              var cls = a.colorKey ? ('hl-' + a.colorKey) : (a.hasNote ? 'hl-note' : '');
              if (!cls) { return; }
              var loc = (typeof a.locator === 'string') ? (function(){ try { return JSON.parse(a.locator); } catch (e) { return null; } })() : a.locator;
              if (!loc || !loc.blocks) { return; }
              loc.blocks.forEach(function (b) {
                var el = blocks[b.pidx];
                if (!el) { return; }
                var txt = blockText(el);
                var s = b.start, e = b.end;
                if (b.t) {
                  var seg = txt.substring(s, e).replace(/\s+/g, ' ').trim();
                  var exp = String(b.t).replace(/\s+/g, ' ').trim();
                  if (seg !== exp) {
                    var idx = txt.indexOf(String(b.t).trim());
                    if (idx >= 0) { s = idx; e = idx + String(b.t).trim().length; }
                  }
                }
                if (e > s) { wrapBlockRange(el, s, e, a.id, cls); }
              });
            });
          };

          window.clearMarks = clearMarks;

          window.scrollToAnnotation = function (id) {
            var m = document.querySelector('mark[data-ann-id="' + id + '"]');
            if (m) { m.scrollIntoView({ behavior: 'smooth', block: 'center' }); }
          };

          window.scrollToPidx = function (pidx) {
            var el = document.querySelector('[data-pidx="' + pidx + '"]');
            if (el) { el.scrollIntoView({ behavior: 'smooth', block: 'center' }); }
          };

          window.clearSelection = function () {
            var s = window.getSelection();
            if (s) { s.removeAllRanges(); }
          };

          // --- TTS Offline nativo con selección inteligente de voz ---
          window.__ttsReading = false;
          window.__ttsPaused = false;
          window.__ttsIndex = 0;
          window.__ttsBlocks = [];
          window.__ttsRate = 1.0;
          window.__ttsPreferredVoice = '';

          function getBestVoice() {
            if (!('speechSynthesis' in window)) return null;
            var voices = window.speechSynthesis.getVoices() || [];
            if (!voices || voices.length === 0) return null;

            if (window.__ttsPreferredVoice) {
              var found = voices.find(function (v) { return v.name === window.__ttsPreferredVoice; });
              if (found) return found;
            }

            // Detectar idioma preferido (docLang o 'es')
            var docLang = (document.documentElement.lang || 'es').split('-')[0].toLowerCase();
            var matching = voices.filter(function (v) {
              return (v.lang || '').toLowerCase().startsWith(docLang);
            });
            if (matching.length === 0 && docLang !== 'es') {
              matching = voices.filter(function (v) { return (v.lang || '').toLowerCase().startsWith('es'); });
            }
            var list = matching.length > 0 ? matching : voices;

            // Prioridad absoluta: Voces Naturales / Neuronales (Jorge Natural, Elvira Natural, etc.)
            var natural = list.find(function (v) {
              var n = (v.name || '').toLowerCase();
              return n.includes('natural') || n.includes('neural') || n.includes('online');
            });
            if (natural) return natural;

            return list[0] || null;
          }

          function notifyVoices() {
            if (!('speechSynthesis' in window)) return;
            var voices = window.speechSynthesis.getVoices() || [];
            if (!voices || voices.length === 0) return;

            var best = getBestVoice();
            var payload = voices.map(function (v) {
              var n = (v.name || '').toLowerCase();
              return {
                name: v.name,
                lang: v.lang,
                isNatural: n.includes('natural') || n.includes('neural') || n.includes('online'),
                isDefault: best ? (best.name === v.name) : false
              };
            });
            post({ type: 'tts-voices', voices: payload });
          }

          if ('speechSynthesis' in window) {
            window.speechSynthesis.onvoiceschanged = notifyVoices;
            setTimeout(notifyVoices, 300);
          }

          window.notifyTTSVoices = function () {
            notifyVoices();
          };

          window.setTTSVoice = function (name) {
            window.__ttsPreferredVoice = name || '';
          };

          window.getTTSBlocks = function () {
            var blocks = leafBlocks();
            var res = [];
            for (var i = 0; i < blocks.length; i++) {
              var t = (blocks[i].textContent || '').trim();
              if (t.length > 0) {
                res.push({ index: i, text: t, isHeading: /^H[1-6]$/.test(blocks[i].tagName || '') });
              }
            }
            return res;
          };

          window.highlightTTSBlock = function (index) {
            var blocks = leafBlocks();
            blocks.forEach(function (b) { b.classList.remove('tts-speaking'); });
            var el = blocks[index];
            if (el) {
              el.classList.add('tts-speaking');
              el.scrollIntoView({ behavior: 'smooth', block: 'center' });
            }
          };

          window.clearTTSHighlight = function () {
            leafBlocks().forEach(function (b) { b.classList.remove('tts-speaking'); });
          };

          window.startTTS = function (speed) {
            if (!('speechSynthesis' in window)) { return false; }
            window.stopTTS();
            var blocks = leafBlocks();
            if (!blocks || blocks.length === 0) { return false; }
            window.__ttsBlocks = blocks;
            window.__ttsReading = true;
            window.__ttsPaused = false;
            window.__ttsIndex = 0;
            window.__ttsRate = speed || 1.0;
            speakCurrentBlock();
            return true;
          };

          function speakCurrentBlock() {
            if (!window.__ttsReading || window.__ttsPaused) { return; }
            if (window.__ttsIndex >= window.__ttsBlocks.length) {
              window.stopTTS();
              post({ type: 'tts-state', state: 'stopped' });
              return;
            }
            var el = window.__ttsBlocks[window.__ttsIndex];
            var text = (el.textContent || '').trim();
            if (!text) {
              window.__ttsIndex++;
              speakCurrentBlock();
              return;
            }
            window.__ttsBlocks.forEach(function (b) { b.classList.remove('tts-speaking'); });
            el.classList.add('tts-speaking');
            el.scrollIntoView({ behavior: 'smooth', block: 'center' });

            var utt = new SpeechSynthesisUtterance(text);
            utt.rate = window.__ttsRate || 1.0;
            var voice = getBestVoice();
            if (voice) {
              utt.voice = voice;
              utt.lang = voice.lang;
            }
            utt.onend = function () {
              if (window.__ttsReading && !window.__ttsPaused) {
                window.__ttsIndex++;
                speakCurrentBlock();
              }
            };
            utt.onerror = function () {
              window.stopTTS();
              post({ type: 'tts-state', state: 'stopped' });
            };
            window.speechSynthesis.speak(utt);
            post({ type: 'tts-state', state: 'speaking' });
          }

          window.pauseTTS = function () {
            if (window.speechSynthesis) {
              window.speechSynthesis.pause();
              window.__ttsPaused = true;
              post({ type: 'tts-state', state: 'paused' });
            }
          };

          window.resumeTTS = function () {
            if (window.speechSynthesis) {
              window.speechSynthesis.resume();
              window.__ttsPaused = false;
              if (!window.speechSynthesis.speaking) {
                speakCurrentBlock();
              } else {
                post({ type: 'tts-state', state: 'speaking' });
              }
            }
          };

          window.stopTTS = function () {
            window.__ttsReading = false;
            window.__ttsPaused = false;
            if (window.speechSynthesis) {
              window.speechSynthesis.cancel();
            }
            if (window.__ttsBlocks) {
              window.__ttsBlocks.forEach(function (b) { b.classList.remove('tts-speaking'); });
            }
            post({ type: 'tts-state', state: 'stopped' });
          };

          document.addEventListener('click', function (ev) {
            var t = ev.target;
            var m = t && t.closest ? t.closest('mark[data-ann-id]') : null;
            if (m) { post({ type: 'annotate-click', id: m.getAttribute('data-ann-id') }); }
          });

          var scrollDeb;
          function onScroll() {
            clearTimeout(scrollDeb);
            scrollDeb = setTimeout(function () {
              var max = (document.documentElement.scrollHeight - window.innerHeight);
              var ratio = max > 0 ? (window.scrollY / max) : 0;
              post({ type: 'scroll-progress', scrollY: window.scrollY, ratio: ratio });
            }, 300);
          }
          window.addEventListener('scroll', onScroll, { passive: true });

          window.restoreScroll = function (ratio) {
            try {
              var max = (document.documentElement.scrollHeight - window.innerHeight);
              var targetY = (ratio > 0 && max > 0) ? (ratio * max) : 0;
              window.scrollTo({ top: targetY, behavior: 'instant' });
            } catch (e) {}
          };

          var deb;
          function schedule() { clearTimeout(deb); deb = setTimeout(computeSelection, 160); }
          document.addEventListener('mouseup', schedule);
          document.addEventListener('keyup', schedule);
          document.addEventListener('selectionchange', schedule);

          if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', tagBlocks);
          } else {
            tagBlocks();
          }
        })();
        </script>
        """;
}
