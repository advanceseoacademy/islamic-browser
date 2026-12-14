package app.islamicbrowser

import android.content.Context
import android.net.Uri
import java.io.File
import java.net.URL

/** Same protection as the desktop apps: ~83k adult/gambling domains, keywords, forced Safe Search, adult searches, proxy/VPN sites. */
object Blocker {
    private val blockedDomains = listOf(
        "pornhub.com","xvideos.com","xnxx.com","xhamster.com","redtube.com","youporn.com","brazzers.com",
        "onlyfans.com","chaturbate.com","stripchat.com","livejasmin.com","spankbang.com","eporner.com",
        "redgifs.com","nhentai.net","rule34.xxx","motherless.com","tnaflix.com","fansly.com","cam4.com","bongacams.com",
        "bet365.com","1xbet.com","betway.com","pokerstars.com","888casino.com","stake.com","melbet.com","parimatch.com")
    private val adDomains = listOf(
        "doubleclick.net","googlesyndication.com","googleadservices.com","adservice.google.com",
        "adnxs.com","taboola.com","outbrain.com","popads.net","propellerads.com","exoclick.com","juicyads.com")
    private val proxyDomains = listOf(
        "proxysite.com","hide.me","hidemyass.com","hidester.com","kproxy.com","croxyproxy.com","proxyium.com","4everproxy.com",
        "filterbypass.me","unblock-websites.com","vpnbook.com","whoer.net","anonymouse.org","youtubeunblocked.live","proxfree.com",
        "nordvpn.com","expressvpn.com","protonvpn.com","surfshark.com","cyberghostvpn.com","windscribe.com","tunnelbear.com",
        "hotspotshield.com","privateinternetaccess.com","psiphon.ca","torproject.org","ultrasurf.us","freegate-download.com",
        "translate.goog","translate.googleusercontent.com","webcache.googleusercontent.com")
    private val hostKeywords = listOf("porn", "xxx", "sexcam", "hentai", "casino", "betting", "nudes")
    private val queryParams = setOf("q", "query", "p", "text", "search_query", "wd", "k")

    private val searchHost = Regex("(^|\\.)(google\\.[a-z.]+|bing\\.com|duckduckgo\\.com|yahoo\\.com|yandex\\.[a-z]+|brave\\.com|ecosia\\.org|startpage\\.com|qwant\\.com|ask\\.com|youtube\\.com|baidu\\.com)$", RegexOption.IGNORE_CASE)
    private val badQuery = Regex(
        "(?<![\\p{L}\\p{N}])(porn\\w*|xxx+|nsfw|nudes?|naked|hentai|erotic\\w*|milf|blowjob|handjob|bdsm|fetish|incest|onlyfans|camgirls?|cam girls?|escorts?|call girls?|boobs|pussy|dick pic|rape videos?|" +
        "sex (video|videos|vedio|tape|story|stories|chat|cam|cams|photo|photos|pic|pics|image|images|tube|movie|movies|scandal|clip|clips|film|films|site|sites)|" +
        "(video|videos|tape|chat|cam|story|stories|photo|photos|pics?|movie|movies|clip|clips) sex|" +
        "sexy (video|videos|girl|girls|photo|photos|pic|pics|bhabi|bhabhi)|adult (video|videos|movie|movies|content|site|sites)|desi sex|bhabhi sex|chudai\\w*|" +
        "পর্ন\\p{L}*|সেক্স\\p{L}*|নগ্ন\\p{L}*|ন্যাংটা|নেংটা|ন্যুড|চটি|যৌন (ভিডিও|গল্প|ছবি)|হট ভিডিও|খারাপ ভিডিও|চোদা\\p{L}*|চুদা\\p{L}*|মাগি)(?![\\p{L}\\p{N}])",
        RegexOption.IGNORE_CASE)

    @Volatile private var listed: Set<String> = emptySet()
    val listSize: Int get() = listed.size

    /** Reads the bundled list (and the weekly refreshed one) off the main thread. */
    fun load(ctx: Context) {
        Thread {
            val set = HashSet<String>(100000)
            try { ctx.assets.open("pages/blocklist.txt").bufferedReader().useLines { ls -> ls.forEach { val d = it.trim(); if (d.length > 2 && d[0] != '#') set.add(d.lowercase()) } } } catch (e: Exception) { }
            try { File(ctx.filesDir, "blocklist.txt").takeIf { it.exists() }?.useLines { ls -> ls.forEach { val d = it.trim(); if (d.length > 2 && d[0] != '#') set.add(d.lowercase()) } } } catch (e: Exception) { }
            listed = set
        }.start()
    }

    /** Once a week fetches the newest open-source lists in the background. */
    fun refresh(ctx: Context) {
        Thread {
            try {
                val f = File(ctx.filesDir, "blocklist.txt")
                if (f.exists() && System.currentTimeMillis() - f.lastModified() < 7L * 86400_000) return@Thread
                val set = HashSet<String>()
                for (u in listOf("https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn-only/hosts",
                                 "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/gambling-only/hosts")) {
                    val c = URL(u).openConnection(); c.connectTimeout = 15000; c.readTimeout = 40000
                    c.getInputStream().bufferedReader().useLines { ls -> ls.forEach { line ->
                        val p = line.substringBefore('#').trim().split(Regex("\\s+"))
                        if (p.size >= 2 && (p[0] == "0.0.0.0" || p[0] == "127.0.0.1") && p[1].contains('.')) set.add(p[1].lowercase())
                    } }
                }
                if (set.size < 50000) return@Thread
                f.writeText(set.sorted().joinToString("\n"))
                load(ctx)
            } catch (e: Exception) { }
        }.start()
    }

    private fun matches(host: String, list: List<String>) = list.any { host == it || host.endsWith(".$it") }
    private fun inList(host: String): Boolean {
        val l = listed; var h = host
        while (true) {
            if (l.contains(h)) return true
            val i = h.indexOf('.'); if (i < 0 || h.indexOf('.', i + 1) < 0) return false
            h = h.substring(i + 1)
        }
    }

    val enabled: Boolean get() = Store.bool("Blocker")

    fun isHaram(host: String): Boolean {
        if (!enabled) return false
        val h = host.lowercase()
        return matches(h, blockedDomains) || inList(h) || matches(h, proxyDomains) || hostKeywords.any { h.contains(it) }
    }
    fun isAd(host: String) = enabled && matches(host.lowercase(), adDomains)

    fun isBadSearch(url: String): Boolean {
        if (!enabled) return false
        val u = try { Uri.parse(url) } catch (e: Exception) { return false }
        val host = u.host?.lowercase() ?: return false
        if (!searchHost.containsMatchIn(host)) return false
        for (name in u.queryParameterNames) {
            if (name.lowercase() !in queryParams) continue
            for (v in u.getQueryParameters(name)) if (v != null && badQuery.containsMatchIn(v)) return true
        }
        return false
    }

    /** Same search URL with Safe Search forced on, or null if nothing to change. */
    fun safeSearchUrl(url: String): String? {
        if (!enabled) return null
        val u = try { Uri.parse(url) } catch (e: Exception) { return null }
        val host = u.host?.lowercase() ?: return null; val p = u.path ?: ""
        val rule: Pair<String, String> = when {
            Regex("(^|\\.)google\\.[a-z.]+$").containsMatchIn(host) && (p == "/search" || p.startsWith("/imgres")) -> "safe" to "active"
            host.endsWith("bing.com") && p.contains("/search") -> "adlt" to "strict"
            host.endsWith("duckduckgo.com") && (p == "/" || p == "/html" || p == "/html/") && (u.encodedQuery ?: "").contains("q=") -> "kp" to "1"
            host.endsWith("search.yahoo.com") && p.contains("/search") -> "vm" to "r"
            else -> return null
        }
        val parts = (u.encodedQuery ?: "").split('&').filter { it.isNotEmpty() }.toMutableList()
        val i = parts.indexOfFirst { it.startsWith(rule.first + "=", ignoreCase = true) }
        if (i >= 0) { if (parts[i].substringAfter('=') == rule.second) return null; parts[i] = rule.first + "=" + rule.second }
        else parts.add(rule.first + "=" + rule.second)
        return u.buildUpon().encodedQuery(parts.joinToString("&")).build().toString()
    }

    fun needsYouTubeRestrict(host: String): Boolean {
        if (!enabled) return false
        val h = host.lowercase(); return h.endsWith("youtube.com") || h.endsWith("youtube-nocookie.com")
    }

    const val PAGE = """<!doctype html><meta charset=utf-8><meta name=viewport content="width=device-width,initial-scale=1"><title>Blocked</title>
<body style="font-family:sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding:15vh 20px 0">
<h1>🚫 এই সাইটটি ব্লক করা হয়েছে</h1><p style="font-size:20px">أعوذ بالله من الشيطان الرجيم</p>
<p>Islamic Browser এই সাইটটিকে অনুচিত কনটেন্ট হিসেবে চিহ্নিত করেছে। আল্লাহ আমাদের হেফাজত করুন।</p></body>"""
    const val SEARCH_PAGE = """<!doctype html><meta charset=utf-8><meta name=viewport content="width=device-width,initial-scale=1"><title>Blocked</title>
<body style="font-family:sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding:15vh 20px 0">
<h1>🚫 এই সার্চটি ব্লক করা হয়েছে</h1><p style="font-size:20px">قُل لِّلْمُؤْمِنِينَ يَغُضُّوا مِنْ أَبْصَارِهِمْ</p>
<p>মুমিনদের বলুন, তারা যেন তাদের দৃষ্টি নত রাখে। (সূরা নূর ২৪:৩০)</p></body>"""
}
