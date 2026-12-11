import WebKit

/// Injected into every web page (isolated content world): offers to save logins and autofills saved ones.
/// The page origin is taken from the browser (frameInfo), never from this script's payload.
enum PasswordScript {
    static let world = WKContentWorld.world(name: "ib-pm")

    static let source = #"""
    (() => {
      if (window.top !== window || location.protocol === 'islamic:') return;
      const send = m => window.webkit.messageHandlers.pm.postMessage(m);
      const vis = e => { const r = e.getBoundingClientRect(), s = getComputedStyle(e); return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none'; };
      const pwField = () => [...document.querySelectorAll('input[type=password]')].find(vis);
      const userField = pw => { const sc = pw.form || document; let u = null;
        for (const i of sc.querySelectorAll('input:not([type]),input[type=text],input[type=email],input[type=tel]'))
          if (vis(i) && (pw.compareDocumentPosition(i) & Node.DOCUMENT_POSITION_PRECEDING)) u = i; return u; };
      const seen = new WeakSet();
      const ask = () => { const pw = pwField(); if (pw && !seen.has(pw) && !pw.value) { seen.add(pw); send({a: 'req'}); } };
      const setv = (el, v) => { Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(el, v);
        el.dispatchEvent(new Event('input', {bubbles: true})); el.dispatchEvent(new Event('change', {bubbles: true})); };
      window.__ibFill = d => { const pw = pwField(); if (!pw) return; const u = userField(pw); if (u && d.u) setv(u, d.u); setv(pw, d.p); };
      const snap = () => { const pw = [...document.querySelectorAll('input[type=password]')].find(p => p.value); if (!pw) return;
        const u = userField(pw); send({a: 'sub', u: u ? u.value : '', p: pw.value}); };
      document.addEventListener('submit', snap, true);
      document.addEventListener('click', e => { const b = e.target.closest && e.target.closest('button,input[type=submit],input[type=button],[role=button]');
        if (b && document.querySelector('input[type=password]')) snap(); }, true);
      document.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target && e.target.type === 'password') snap(); }, true);
      let t; document.addEventListener('DOMContentLoaded', () => { ask();
        new MutationObserver(() => { clearTimeout(t); t = setTimeout(ask, 400); }).observe(document.documentElement, {childList: true, subtree: true}); });
      setTimeout(ask, 700);
    })();
    """#
}
