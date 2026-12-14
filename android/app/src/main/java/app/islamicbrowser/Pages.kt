package app.islamicbrowser

import android.content.Context
import android.webkit.WebResourceResponse
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayInputStream
import java.net.URL

/** Serves the shared HTML pages (home, settings, history, bookmarks) at https://islamic.home/<file> from the app's assets. */
object Pages {
    const val HOST = "islamic.home"
    const val HOME = "https://islamic.home/home.html"
    const val SETTINGS = "https://islamic.home/settings.html"
    const val HISTORY = "https://islamic.home/history.html"
    const val BOOKMARKS = "https://islamic.home/bookmarks.html"

    /** Makes the pages (written for WebView2's chrome.webview API) work unchanged on Android. */
    private const val SHIM = """(function(){var L=[];window.chrome=window.chrome||{};
window.chrome.webview={postMessage:function(m){ibNative.postMessage(JSON.stringify(m))},
addEventListener:function(t,f,o){if(t==='message')L.push({f:f,once:!!(o&&o.once)})},
removeEventListener:function(t,f){L=L.filter(function(x){return x.f!==f})}};
window.__ibRecv=function(d){var c=L.slice();L=L.filter(function(x){return !x.once});c.forEach(function(x){try{x.f({data:d})}catch(e){}})};
var s=document.createElement('style');s.textContent='.nomobile{display:none!important}';
document.addEventListener('DOMContentLoaded',function(){document.head.appendChild(s)});})();"""

    fun serve(ctx: Context, path: String): WebResourceResponse {
        var name = path.trimStart('/'); if (name.isEmpty()) name = "home.html"
        if (name.contains("..")) return notFound()
        return try {
            val bytes = ctx.assets.open("pages/$name").use { it.readBytes() }
            val ext = name.substringAfterLast('.', "").lowercase()
            if (ext == "html") {
                val html = String(bytes, Charsets.UTF_8).replaceFirst("<head>", "<head><script>$SHIM</script>")
                WebResourceResponse("text/html", "utf-8", ByteArrayInputStream(html.toByteArray(Charsets.UTF_8)))
            } else {
                val mime = mapOf("png" to "image/png", "css" to "text/css", "js" to "text/javascript", "json" to "application/json")[ext] ?: "application/octet-stream"
                WebResourceResponse(mime, null, ByteArrayInputStream(bytes))
            }
        } catch (e: Exception) { notFound() }
    }
    private fun notFound() = WebResourceResponse("text/plain", "utf-8", 404, "Not Found", emptyMap(), ByteArrayInputStream(ByteArray(0)))

    /** Address-bar / home-page suggestions: bookmarks, history, then the search engine's own suggestions. */
    fun suggestions(q: String): JSONArray {
        val out = JSONArray(); val ql = q.lowercase()
        if (q.length >= 2) {
            val seen = HashSet<String>(); var nb = 0
            for (i in 0 until Store.bookmarks.length()) {
                val b = Store.bookmarks.getJSONObject(i); val t = b.optString("Title"); val u = b.optString("Url")
                if ((t.lowercase().contains(ql) || u.lowercase().contains(ql)) && seen.add(u)) {
                    out.put(JSONObject().put("text", if (t.isEmpty()) u else t).put("url", u).put("kind", "B")); if (++nb >= 2) break
                }
            }
            var nh = 0
            for (i in Store.history.length() - 1 downTo 0) {
                val h = Store.history.getJSONObject(i); val t = h.optString("Title"); val u = h.optString("Url")
                if ((t.lowercase().contains(ql) || u.lowercase().contains(ql)) && seen.add(u)) {
                    out.put(JSONObject().put("text", if (t.isEmpty()) u else t).put("url", u).put("kind", "H")); if (++nh >= 2) break
                }
            }
        }
        if (Store.bool("SearchSuggest") && q.isNotBlank()) {
            try {
                val c = URL("https://suggestqueries.google.com/complete/search?client=firefox&q=" + java.net.URLEncoder.encode(q, "UTF-8")).openConnection()
                c.connectTimeout = 3000; c.readTimeout = 3000
                val arr = JSONArray(c.getInputStream().bufferedReader().readText()).getJSONArray(1)
                for (i in 0 until minOf(arr.length(), 6)) out.put(JSONObject().put("text", arr.getString(i)).put("kind", "S"))
            } catch (e: Exception) { }
        }
        return out
    }
}
