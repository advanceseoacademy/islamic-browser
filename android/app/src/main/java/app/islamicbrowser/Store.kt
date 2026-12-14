package app.islamicbrowser

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.security.MessageDigest
import java.security.SecureRandom
import android.util.Base64

/** Small JSON-file persistence: settings, bookmarks, history, PIN (same setting names as the desktop apps). */
object Store {
    lateinit var dir: File
    var settings = JSONObject()
    var bookmarks = JSONArray()   // [{Title, Url}]
    var history = JSONArray()     // [{Title, Url, Time(ms)}]

    private val defaults = mapOf<String, Any>(
        "SearchEngine" to "google", "Blocker" to true, "Azan" to true, "Chip" to true, "Method" to 1, "Theme" to "auto",
        "SavePasswords" to true, "AutoFill" to true, "RestoreTabs" to true, "SearchSuggest" to true,
        "CityName" to "", "CityLat" to 0.0, "CityLon" to 0.0,
    )

    fun init(ctx: Context) {
        dir = ctx.filesDir
        settings = readObj("settings.json")
        for ((k, v) in defaults) if (!settings.has(k)) settings.put(k, v)
        bookmarks = readArr("bookmarks.json")
        history = readArr("history.json")
    }

    private fun read(name: String): String? = try { File(dir, name).readText() } catch (e: Exception) { null }
    private fun readObj(name: String) = try { JSONObject(read(name) ?: "{}") } catch (e: Exception) { JSONObject() }
    private fun readArr(name: String) = try { JSONArray(read(name) ?: "[]") } catch (e: Exception) { JSONArray() }
    private fun write(name: String, text: String) { try { File(dir, name).writeText(text) } catch (e: Exception) { } }

    fun saveSettings() = write("settings.json", settings.toString())
    fun saveBookmarks() = write("bookmarks.json", bookmarks.toString())
    fun saveHistory() = write("history.json", history.toString())

    fun str(k: String): String = settings.optString(k, "")
    fun bool(k: String): Boolean = settings.optBoolean(k, true)

    fun searchUrl(q: String): String {
        val e = java.net.URLEncoder.encode(q, "UTF-8")
        return when (str("SearchEngine")) {
            "duckduckgo" -> "https://duckduckgo.com/?q=$e"
            "bing" -> "https://www.bing.com/search?q=$e"
            else -> "https://www.google.com/search?q=$e"
        }
    }

    // ---- bookmarks ----
    fun isBookmarked(url: String): Boolean { for (i in 0 until bookmarks.length()) if (bookmarks.getJSONObject(i).optString("Url") == url) return true; return false }
    fun toggleBookmark(title: String, url: String): Boolean {   // returns true if now bookmarked
        for (i in 0 until bookmarks.length()) if (bookmarks.getJSONObject(i).optString("Url") == url) { bookmarks.remove(i); saveBookmarks(); return false }
        val n = JSONArray(); n.put(JSONObject().put("Title", title).put("Url", url))
        for (i in 0 until bookmarks.length()) n.put(bookmarks.get(i))
        bookmarks = n; saveBookmarks(); return true
    }
    fun deleteBookmark(url: String) {
        val n = JSONArray()
        for (i in 0 until bookmarks.length()) if (bookmarks.getJSONObject(i).optString("Url") != url) n.put(bookmarks.get(i))
        bookmarks = n; saveBookmarks()
    }

    // ---- history ----
    fun addHistory(title: String, url: String) {
        val last = if (history.length() > 0) history.getJSONObject(history.length() - 1) else null
        if (last != null && last.optString("Url") == url) return
        history.put(JSONObject().put("Title", title).put("Url", url).put("Time", System.currentTimeMillis()))
        if (history.length() > 3000) { val n = JSONArray(); for (i in history.length() - 2000 until history.length()) n.put(history.get(i)); history = n }
        saveHistory()
    }
    fun deleteHistory(url: String) {
        val n = JSONArray()
        for (i in 0 until history.length()) if (history.getJSONObject(i).optString("Url") != url) n.put(history.get(i))
        history = n; saveHistory()
    }
    fun clearHistory() { history = JSONArray(); saveHistory() }
    /** newest first, at most 500 (what history.html expects) */
    fun recentHistory(): JSONArray {
        val n = JSONArray(); var i = history.length() - 1
        while (i >= 0 && n.length() < 500) { n.put(history.get(i)); i-- }
        return n
    }

    // ---- session ----
    fun saveSession(urls: List<String>, selected: Int) {
        write("session.json", JSONObject().put("Urls", JSONArray(urls)).put("Selected", selected).toString())
    }
    fun loadSession(): Pair<List<String>, Int>? {
        val o = try { JSONObject(read("session.json") ?: return null) } catch (e: Exception) { return null }
        val a = o.optJSONArray("Urls") ?: return null
        val l = (0 until a.length()).map { a.getString(it) }
        return if (l.isEmpty()) null else Pair(l, o.optInt("Selected", 0))
    }
}

/** Optional PIN that protects the blocker switch; only a salted, iterated SHA-256 hash is stored. */
object Pin {
    private fun file() = File(Store.dir, "pin.json")
    private var salt: String? = null
    private var hash: String? = null
    private var loaded = false
    private fun load() {
        if (loaded) return; loaded = true
        try { val o = JSONObject(file().readText()); salt = o.getString("salt"); hash = o.getString("hash") } catch (e: Exception) { salt = null; hash = null }
    }
    val has: Boolean get() { load(); return hash != null }
    private fun h(pin: String, s: ByteArray): String {
        val md = MessageDigest.getInstance("SHA-256")
        var x = md.digest(s + pin.toByteArray())
        repeat(100_000) { x = md.digest(x + s) }
        return Base64.encodeToString(x, Base64.NO_WRAP)
    }
    fun verify(pin: String?): Boolean {
        load(); if (hash == null) return true
        if (pin.isNullOrEmpty()) return false
        return h(pin, Base64.decode(salt, Base64.NO_WRAP)) == hash
    }
    fun set(pin: String): Boolean {
        if (pin.length < 4 || pin.length > 32) return false
        val s = ByteArray(16).also { SecureRandom().nextBytes(it) }
        salt = Base64.encodeToString(s, Base64.NO_WRAP); hash = h(pin, s); loaded = true
        try { file().writeText(JSONObject().put("salt", salt).put("hash", hash).toString()) } catch (e: Exception) { }
        return true
    }
    fun clear() { salt = null; hash = null; loaded = true; try { file().delete() } catch (e: Exception) { } }
}
