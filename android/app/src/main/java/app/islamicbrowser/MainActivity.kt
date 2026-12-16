package app.islamicbrowser

import android.app.Activity
import android.app.AlertDialog
import android.app.DownloadManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.res.ColorStateList
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.util.TypedValue
import android.view.Gravity
import android.view.KeyEvent
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.webkit.ConsoleMessage
import android.webkit.CookieManager
import android.webkit.JsResult
import android.webkit.URLUtil
import android.webkit.ValueCallback
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.PopupMenu
import android.widget.ProgressBar
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.webkit.WebMessageCompat
import androidx.webkit.WebSettingsCompat
import androidx.webkit.WebViewCompat
import androidx.webkit.WebViewFeature
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayInputStream

class Tab(val web: WebView) { var title = ""; var url = "" }

class MainActivity : Activity() {
    private val tabs = ArrayList<Tab>()
    private var cur = -1
    private val currentTab: Tab? get() = tabs.getOrNull(cur)

    private lateinit var frame: FrameLayout
    private lateinit var content: FrameLayout
    private lateinit var address: EditText
    private lateinit var starBtn: TextView
    private lateinit var reloadBtn: TextView
    private lateinit var tabsBtn: TextView
    private lateinit var progress: ProgressBar
    private lateinit var suggestBox: LinearLayout
    private lateinit var findBar: LinearLayout
    private lateinit var findBox: EditText
    private lateinit var findCount: TextView
    private lateinit var switcher: ScrollView
    private lateinit var switcherList: LinearLayout
    private var fileCb: ValueCallback<Array<Uri>>? = null
    private var customView: View? = null
    private var customCb: WebChromeClient.CustomViewCallback? = null
    private var suggestSeq = 0
    private var desktop = false

    private val dark: Boolean get() = when (Store.str("Theme")) {
        "dark" -> true
        "light" -> false
        else -> (resources.configuration.uiMode and android.content.res.Configuration.UI_MODE_NIGHT_MASK) == android.content.res.Configuration.UI_MODE_NIGHT_YES
    }
    private val cSurface get() = if (dark) 0xFF20312A.toInt() else 0xFFF7FAF8.toInt()
    private val cText get() = if (dark) 0xFFE3EFE9.toInt() else 0xFF13322A.toInt()
    private val cMuted get() = if (dark) 0xFF8FB0A2.toInt() else 0xFF6B8279.toInt()
    private val cField get() = if (dark) 0xFF2E433A.toInt() else 0xFFE8F0EC.toInt()
    private val cAccent get() = if (dark) 0xFF3FB593.toInt() else 0xFF14705A.toInt()
    private val cLine get() = if (dark) 0xFF344B41.toInt() else 0xFFDCEAE3.toInt()
    private fun dp(v: Int) = (v * resources.displayMetrics.density + 0.5f).toInt()

    // ---------------------------------------------------------------- lifecycle
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED)
            requestPermissions(arrayOf(android.Manifest.permission.POST_NOTIFICATIONS), 77)
        Store.init(this)
        Blocker.load(this); Blocker.refresh(this)
        window.statusBarColor = cSurface; window.navigationBarColor = cSurface
        @Suppress("DEPRECATION")
        window.decorView.systemUiVisibility = if (dark) 0 else View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR
        buildUi()

        val data = intent?.data
        val session = if (data == null && Store.bool("RestoreTabs")) Store.loadSession() else null
        if (session != null) {
            session.first.forEach { newTab(it, select = false) }
            select(session.second.coerceIn(0, tabs.size - 1))
        } else newTab(data?.toString() ?: Pages.HOME)
        checkForUpdate()
    }

    override fun onNewIntent(intent: Intent?) {
        super.onNewIntent(intent)
        intent?.data?.let { newTab(it.toString()) }
    }

    override fun onPause() {
        super.onPause()
        Store.saveSession(tabs.map { it.web.url ?: it.url }.filter { it.isNotEmpty() }, cur.coerceAtLeast(0))
        CookieManager.getInstance().flush()
    }

    override fun onDestroy() {
        tabs.forEach { try { it.web.destroy() } catch (e: Exception) { } }
        super.onDestroy()
    }

    @Deprecated("Deprecated in Java")
    override fun onBackPressed() {
        when {
            customView != null -> hideCustomView()
            switcher.visibility == View.VISIBLE -> switcher.visibility = View.GONE
            suggestBox.visibility == View.VISIBLE -> { suggestBox.visibility = View.GONE; address.clearFocus() }
            findBar.visibility == View.VISIBLE -> closeFind()
            currentTab?.web?.canGoBack() == true -> currentTab?.web?.goBack()
            tabs.size > 1 -> closeTab(cur)
            else -> moveTaskToBack(true)
        }
    }

    @Deprecated("Deprecated in Java")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        if (requestCode == 77) {
            fileCb?.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(resultCode, data)); fileCb = null
        } else super.onActivityResult(requestCode, resultCode, data)
    }

    // ---------------------------------------------------------------- UI
    private fun label(text: String, size: Float = 20f): TextView = TextView(this).apply {
        this.text = text; setTextSize(TypedValue.COMPLEX_UNIT_SP, size); setTextColor(cText); gravity = Gravity.CENTER
        isClickable = true; isFocusable = true
        setBackgroundResource(android.R.drawable.list_selector_background)
    }

    private fun buildUi() {
        frame = FrameLayout(this)
        val col = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(cSurface) }
        frame.addView(col, FrameLayout.LayoutParams(-1, -1))

        // ---- top bar: address + star + reload
        val top = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(8), dp(6), dp(4), dp(6)); setBackgroundColor(cSurface)
        }
        address = EditText(this).apply {
            setSingleLine(); hint = "সার্চ করুন বা ঠিকানা লিখুন"; setHintTextColor(cMuted); setTextColor(cText)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f); setSelectAllOnFocus(true)
            imeOptions = EditorInfo.IME_ACTION_GO; inputType = InputType.TYPE_TEXT_VARIATION_URI or InputType.TYPE_CLASS_TEXT
            background = GradientDrawable().apply { cornerRadius = dp(22).toFloat(); setColor(cField) }
            setPadding(dp(16), 0, dp(16), 0)
        }
        top.addView(address, LinearLayout.LayoutParams(0, dp(42), 1f))
        starBtn = label("☆", 22f); reloadBtn = label("⟳", 22f)
        top.addView(starBtn, LinearLayout.LayoutParams(dp(42), dp(42)))
        top.addView(reloadBtn, LinearLayout.LayoutParams(dp(42), dp(42)))
        col.addView(top, LinearLayout.LayoutParams(-1, -2))

        progress = ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply {
            max = 100; progressTintList = ColorStateList.valueOf(cAccent); visibility = View.INVISIBLE
        }
        col.addView(progress, LinearLayout.LayoutParams(-1, dp(3)))

        // ---- find bar
        findBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; visibility = View.GONE
            setPadding(dp(10), dp(4), dp(4), dp(4)); setBackgroundColor(cSurface)
        }
        findBox = EditText(this).apply {
            setSingleLine(); hint = "পেজে খুঁজুন"; setHintTextColor(cMuted); setTextColor(cText); setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
            imeOptions = EditorInfo.IME_ACTION_SEARCH
            background = GradientDrawable().apply { cornerRadius = dp(18).toFloat(); setColor(cField) }; setPadding(dp(14), 0, dp(14), 0)
        }
        findCount = TextView(this).apply { setTextColor(cMuted); setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f); setPadding(dp(8), 0, dp(4), 0) }
        val fUp = label("▲", 16f); val fDn = label("▼", 16f); val fX = label("✕", 16f)
        findBar.addView(findBox, LinearLayout.LayoutParams(0, dp(38), 1f)); findBar.addView(findCount)
        for (b in listOf(fUp, fDn, fX)) findBar.addView(b, LinearLayout.LayoutParams(dp(40), dp(40)))
        col.addView(findBar, LinearLayout.LayoutParams(-1, -2))

        // ---- content (web views) + overlays
        content = FrameLayout(this).apply { setBackgroundColor(cSurface) }
        col.addView(content, LinearLayout.LayoutParams(-1, 0, 1f))

        suggestBox = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(cSurface); visibility = View.GONE }
        val sv = ScrollView(this).apply { addView(suggestBox) }
        suggestBox.tag = sv
        content.addView(sv, FrameLayout.LayoutParams(-1, -2))
        sv.visibility = View.GONE

        switcher = ScrollView(this).apply { setBackgroundColor(if (dark) 0xFF0E1A16.toInt() else 0xFFF3F7F4.toInt()); visibility = View.GONE }
        switcherList = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(dp(12), dp(12), dp(12), dp(12)) }
        switcher.addView(switcherList)
        content.addView(switcher, FrameLayout.LayoutParams(-1, -1))

        // ---- bottom bar
        val bottom = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; setBackgroundColor(cSurface); gravity = Gravity.CENTER_VERTICAL }
        val back = label("‹", 30f); val fwd = label("›", 30f); val home = label("⌂", 24f)
        tabsBtn = label("1", 14f).apply {
            typeface = Typeface.DEFAULT_BOLD
            background = GradientDrawable().apply { setStroke(dp(2), cText); cornerRadius = dp(6).toFloat(); setColor(Color.TRANSPARENT) }
        }
        tabsBtn.isClickable = false; tabsBtn.isFocusable = false
        val menu = label("⋮", 26f)
        val tabsWrap = FrameLayout(this).apply { addView(tabsBtn, FrameLayout.LayoutParams(dp(26), dp(26), Gravity.CENTER)); isClickable = true }
        for (v in listOf<View>(back, fwd, home, tabsWrap, menu)) bottom.addView(v, LinearLayout.LayoutParams(0, dp(52), 1f))
        val line = View(this).apply { setBackgroundColor(cLine) }
        col.addView(line, LinearLayout.LayoutParams(-1, 1))
        col.addView(bottom, LinearLayout.LayoutParams(-1, -2))
        setContentView(frame)

        // ---- behaviour
        back.setOnClickListener { currentTab?.web?.let { if (it.canGoBack()) it.goBack() } }
        fwd.setOnClickListener { currentTab?.web?.let { if (it.canGoForward()) it.goForward() } }
        home.setOnClickListener { navigate(Pages.HOME) }
        tabsWrap.setOnClickListener { toggleSwitcher() }
        menu.setOnClickListener { showMenu(it) }
        reloadBtn.setOnClickListener { currentTab?.web?.let { w -> if (progress.visibility == View.VISIBLE) w.stopLoading() else w.reload() } }
        starBtn.setOnClickListener { toggleBookmark() }
        address.setOnEditorActionListener { _, _, _ -> go(address.text.toString()); true }
        address.setOnFocusChangeListener { _, f ->
            if (f) { currentTab?.web?.url?.takeIf { !it.startsWith("https://${Pages.HOST}") }?.let { address.setText(it); address.selectAll() } }
            else { hideSuggest(); showAddressFor(currentTab) }
        }
        address.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun afterTextChanged(s: Editable?) { if (address.hasFocus()) requestSuggest(s?.toString() ?: "") }
        })
        findBox.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun afterTextChanged(s: Editable?) { val t = s?.toString() ?: ""; if (t.isEmpty()) { currentTab?.web?.clearMatches(); findCount.text = "" } else currentTab?.web?.findAllAsync(t) }
        })
        findBox.setOnEditorActionListener { _, _, _ -> currentTab?.web?.findNext(true); true }
        fUp.setOnClickListener { currentTab?.web?.findNext(false) }
        fDn.setOnClickListener { currentTab?.web?.findNext(true) }
        fX.setOnClickListener { closeFind() }
    }

    private fun hideKeyboard(v: View) { (getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager).hideSoftInputFromWindow(v.windowToken, 0) }

    // ---------------------------------------------------------------- tabs
    private fun newTab(url: String, select: Boolean = true) {
        val web = createWebView()
        val tab = Tab(web); tab.url = url
        tabs.add(tab); content.addView(web, 0, FrameLayout.LayoutParams(-1, -1)); web.visibility = View.GONE
        loadUrl(web, url)
        if (select) select(tabs.size - 1)
        updateTabCount()
    }

    private fun select(i: Int) {
        if (i < 0 || i >= tabs.size) return
        cur = i
        tabs.forEachIndexed { k, t -> t.web.visibility = if (k == i) View.VISIBLE else View.GONE }
        switcher.visibility = View.GONE
        findBar.visibility = View.GONE
        showAddressFor(tabs[i]); updateChrome(); updateTabCount()
    }

    private fun closeTab(i: Int) {
        if (i < 0 || i >= tabs.size) return
        val t = tabs.removeAt(i)
        content.removeView(t.web); t.web.destroy()
        if (tabs.isEmpty()) { newTab(Pages.HOME); return }
        select(if (cur >= tabs.size) tabs.size - 1 else if (i < cur) cur - 1 else minOf(cur, tabs.size - 1))
        if (switcher.visibility == View.VISIBLE) fillSwitcher()
    }

    private fun updateTabCount() { tabsBtn.text = tabs.size.toString() }

    private fun toggleSwitcher() {
        if (switcher.visibility == View.VISIBLE) { switcher.visibility = View.GONE; return }
        hideKeyboard(address); address.clearFocus(); fillSwitcher(); switcher.visibility = View.VISIBLE
    }

    private fun fillSwitcher() {
        switcherList.removeAllViews()
        tabs.forEachIndexed { i, t ->
            val row = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; setPadding(dp(16), dp(10), dp(6), dp(10))
                background = GradientDrawable().apply { cornerRadius = dp(14).toFloat(); setColor(if (i == cur) (if (dark) 0xFF27503F.toInt() else 0xFFD2EADF.toInt()) else cSurface) }
            }
            val box = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
            box.addView(TextView(this).apply { text = t.title.ifEmpty { "নতুন ট্যাব" }; setTextColor(cText); setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f); setSingleLine(); ellipsize = android.text.TextUtils.TruncateAt.END; typeface = Typeface.DEFAULT_BOLD })
            box.addView(TextView(this).apply { text = shortUrl(t.web.url ?: t.url); setTextColor(cMuted); setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f); setSingleLine(); ellipsize = android.text.TextUtils.TruncateAt.END })
            row.addView(box, LinearLayout.LayoutParams(0, -2, 1f))
            val x = label("✕", 18f); row.addView(x, LinearLayout.LayoutParams(dp(44), dp(44)))
            x.setOnClickListener { closeTab(i) }
            row.setOnClickListener { select(i) }
            val lp = LinearLayout.LayoutParams(-1, -2); lp.bottomMargin = dp(8)
            switcherList.addView(row, lp)
        }
        val add = TextView(this).apply {
            text = "＋  নতুন ট্যাব"; setTextColor(Color.WHITE); gravity = Gravity.CENTER; setTextSize(TypedValue.COMPLEX_UNIT_SP, 16f); typeface = Typeface.DEFAULT_BOLD
            background = GradientDrawable().apply { cornerRadius = dp(24).toFloat(); setColor(0xFF14705A.toInt()) }
        }
        add.setOnClickListener { newTab(Pages.HOME) }
        switcherList.addView(add, LinearLayout.LayoutParams(-1, dp(48)))
    }

    // ---------------------------------------------------------------- navigation
    private fun shortUrl(u: String) = if (u.startsWith("https://${Pages.HOST}")) "হোম" else u.removePrefix("https://").removePrefix("http://").removePrefix("www.").trimEnd('/')

    private fun showAddressFor(t: Tab?) {
        if (address.hasFocus()) return
        val u = t?.web?.url ?: t?.url ?: ""
        address.setText(if (u.startsWith("https://${Pages.HOST}") || u == "about:blank") "" else shortUrl(u))
    }

    private fun updateChrome() {
        val t = currentTab ?: return
        val u = t.web.url ?: t.url
        starBtn.text = if (Store.isBookmarked(u)) "★" else "☆"
        starBtn.setTextColor(if (Store.isBookmarked(u)) 0xFFD4AF37.toInt() else cText)
        reloadBtn.text = if (progress.visibility == View.VISIBLE) "✕" else "⟳"
    }

    /** Typed text -> URL or search. */
    private fun go(raw: String) {
        val t = raw.trim(); if (t.isEmpty()) return
        hideKeyboard(address); address.clearFocus(); hideSuggest()
        val isUrl = !t.contains(' ') && (t.startsWith("http://") || t.startsWith("https://") || Regex("^[\\w-]+(\\.[\\w-]+)+(:\\d+)?(/.*)?$").matches(t) || t.startsWith("localhost"))
        navigate(if (isUrl) (if (t.contains("://")) t else "https://$t") else Store.searchUrl(t))
    }

    private fun navigate(url: String) {
        val tab = currentTab ?: return newTab(url)
        loadUrl(tab.web, url)
    }

    /** All main-frame navigations pass the blocker here and in shouldInterceptRequest. */
    private fun loadUrl(web: WebView, url: String) {
        val u = try { Uri.parse(url) } catch (e: Exception) { null }
        val host = u?.host
        if (host != null && host != Pages.HOST && (u.scheme == "http" || u.scheme == "https")) {
            if (Blocker.isHaram(host)) { showBlocked(web, url, Blocker.PAGE); return }
            if (Blocker.isBadSearch(url)) { showBlocked(web, url, Blocker.SEARCH_PAGE); return }
            Blocker.safeSearchUrl(url)?.let { web.loadUrl(it); return }
            if (Blocker.needsYouTubeRestrict(host)) { web.loadUrl(url, mapOf("YouTube-Restrict" to "Strict")); return }
        }
        web.loadUrl(url)
    }

    private fun showBlocked(web: WebView, url: String, html: String) { web.loadDataWithBaseURL(url, html, "text/html", "utf-8", url) }

    private fun toggleBookmark() {
        val t = currentTab ?: return; val u = t.web.url ?: return
        if (u.startsWith("https://${Pages.HOST}")) { Toast.makeText(this, "এই পেজ বুকমার্ক করা যায় না", Toast.LENGTH_SHORT).show(); return }
        val now = Store.toggleBookmark(t.title.ifEmpty { u }, u)
        Toast.makeText(this, if (now) "বুকমার্ক করা হয়েছে" else "বুকমার্ক সরানো হয়েছে", Toast.LENGTH_SHORT).show()
        updateChrome()
    }

    // ---------------------------------------------------------------- suggestions
    private fun requestSuggest(q: String) {
        val id = ++suggestSeq
        if (q.isBlank() || q.length < 2) { hideSuggest(); return }
        Thread {
            val arr = Pages.suggestions(q)
            runOnUiThread { if (id == suggestSeq && address.hasFocus()) showSuggest(arr) }
        }.start()
    }

    private fun showSuggest(arr: JSONArray) {
        val sv = suggestBox.tag as View
        suggestBox.removeAllViews()
        if (arr.length() == 0) { sv.visibility = View.GONE; suggestBox.visibility = View.GONE; return }
        for (i in 0 until arr.length()) {
            val o = arr.getJSONObject(i); val kind = o.optString("kind"); val text = o.optString("text"); val url = o.optString("url")
            val tv = TextView(this).apply {
                this.text = (when (kind) { "B" -> "⭐  "; "H" -> "🕘  "; else -> "🔍  " }) + text
                setTextColor(cText); setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f); setSingleLine(); ellipsize = android.text.TextUtils.TruncateAt.END
                setPadding(dp(18), dp(12), dp(18), dp(12)); setBackgroundResource(android.R.drawable.list_selector_background)
            }
            tv.setOnClickListener { if (url.isNotEmpty()) { hideKeyboard(address); address.clearFocus(); hideSuggest(); navigate(url) } else go(text) }
            suggestBox.addView(tv, LinearLayout.LayoutParams(-1, -2))
        }
        suggestBox.visibility = View.VISIBLE; sv.visibility = View.VISIBLE
    }

    private fun hideSuggest() { suggestSeq++; (suggestBox.tag as? View)?.visibility = View.GONE; suggestBox.visibility = View.GONE }

    // ---------------------------------------------------------------- menu
    private fun showMenu(anchor: View) {
        val t = currentTab ?: return
        val m = PopupMenu(this, anchor)
        m.menu.add(0, 1, 0, "নতুন ট্যাব")
        m.menu.add(0, 2, 0, if (Store.isBookmarked(t.web.url ?: "")) "বুকমার্ক সরান" else "বুকমার্ক করুন")
        m.menu.add(0, 3, 0, "বুকমার্ক")
        m.menu.add(0, 4, 0, "হিস্ট্রি")
        m.menu.add(0, 5, 0, "পেজে খুঁজুন")
        m.menu.add(0, 6, 0, "ডেস্কটপ সাইট").apply { isCheckable = true; isChecked = desktop }
        m.menu.add(0, 7, 0, "শেয়ার / লিংক কপি")
        m.menu.add(0, 8, 0, "সেটিংস")
        m.menu.add(0, 9, 0, "সম্পর্কে")
        m.setOnMenuItemClickListener {
            when (it.itemId) {
                1 -> newTab(Pages.HOME)
                2 -> toggleBookmark()
                3 -> newTab(Pages.BOOKMARKS)
                4 -> newTab(Pages.HISTORY)
                5 -> { findBar.visibility = View.VISIBLE; findBox.requestFocus(); (getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager).showSoftInput(findBox, 0) }
                6 -> setDesktop(!desktop)
                7 -> share()
                8 -> newTab(Pages.SETTINGS)
                9 -> AlertDialog.Builder(this).setTitle("Islamic Browser").setMessage("সংস্করণ " + versionName() + "\n\nহারাম কনটেন্ট ব্লকার, নামাজের সময়, কিবলা ও আরও অনেক কিছু সহ একটি ইসলামিক ব্রাউজার।").setPositiveButton("ঠিক আছে", null).show()
            }
            true
        }
        m.show()
    }

    private fun versionName(): String = try { packageManager.getPackageInfo(packageName, 0).versionName ?: "" } catch (e: Exception) { "" }

    private fun share() {
        val u = currentTab?.web?.url ?: return
        val i = Intent(Intent.ACTION_SEND).apply { type = "text/plain"; putExtra(Intent.EXTRA_TEXT, u) }
        (getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager).setPrimaryClip(ClipData.newPlainText("url", u))
        Toast.makeText(this, "লিংক কপি হয়েছে", Toast.LENGTH_SHORT).show()
        startActivity(Intent.createChooser(i, "শেয়ার করুন"))
    }

    private fun setDesktop(on: Boolean) {
        desktop = on
        val web = currentTab?.web ?: return
        web.settings.userAgentString = if (on) "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36" else null
        web.settings.useWideViewPort = on; web.settings.loadWithOverviewMode = on
        web.reload()
    }

    private fun closeFind() { findBar.visibility = View.GONE; currentTab?.web?.clearMatches(); hideKeyboard(findBox); findBox.setText("") }

    // ---------------------------------------------------------------- web views
    private fun createWebView(): WebView {
        val web = WebView(this)
        web.setBackgroundColor(cSurface)
        val s = web.settings
        s.javaScriptEnabled = true; s.domStorageEnabled = true; s.databaseEnabled = true
        s.setSupportMultipleWindows(true); s.javaScriptCanOpenWindowsAutomatically = true
        s.builtInZoomControls = true; s.displayZoomControls = false; s.setSupportZoom(true)
        s.mediaPlaybackRequiresUserGesture = true
        s.mixedContentMode = WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE
        s.allowFileAccess = false; s.allowContentAccess = false
        CookieManager.getInstance().setAcceptThirdPartyCookies(web, true)
        if (WebViewFeature.isFeatureSupported(WebViewFeature.FORCE_DARK)) {
            @Suppress("DEPRECATION")
            WebSettingsCompat.setForceDark(s, when (Store.str("Theme")) { "dark" -> WebSettingsCompat.FORCE_DARK_ON; "light" -> WebSettingsCompat.FORCE_DARK_OFF; else -> WebSettingsCompat.FORCE_DARK_AUTO })
        }
        if (WebViewFeature.isFeatureSupported(WebViewFeature.FORCE_DARK_STRATEGY)) {
            @Suppress("DEPRECATION")
            WebSettingsCompat.setForceDarkStrategy(s, WebSettingsCompat.DARK_STRATEGY_PREFER_WEB_THEME_OVER_USER_AGENT_DARKENING)
        }
        // our own pages talk to the app through this channel; only https://islamic.home may use it
        if (WebViewFeature.isFeatureSupported(WebViewFeature.WEB_MESSAGE_LISTENER)) {
            WebViewCompat.addWebMessageListener(web, "ibNative", setOf("https://${Pages.HOST}")) { view, message, _, isMainFrame, _ ->
                if (isMainFrame) handlePageMessage(view, message)
            }
        }
        web.webViewClient = object : WebViewClient() {
            override fun shouldInterceptRequest(view: WebView, request: WebResourceRequest): WebResourceResponse? {
                val u = request.url; val host = u.host ?: return null
                if (host == Pages.HOST) return Pages.serve(this@MainActivity, u.path ?: "/")
                if (u.scheme != "http" && u.scheme != "https") return null
                val main = request.isForMainFrame
                if (Blocker.isHaram(host)) return blockedResponse(if (main) Blocker.PAGE else "")
                if (main) {
                    val url = u.toString()
                    if (Blocker.isBadSearch(url)) return blockedResponse(Blocker.SEARCH_PAGE)
                    Blocker.safeSearchUrl(url)?.let { safe -> runOnUiThread { view.loadUrl(safe) }; return emptyResponse() }
                    if (Blocker.needsYouTubeRestrict(host) && !request.requestHeaders.containsKey("YouTube-Restrict")) {
                        runOnUiThread { view.loadUrl(url, mapOf("YouTube-Restrict" to "Strict")) }; return emptyResponse()
                    }
                }
                if (Blocker.isAd(host)) return emptyResponse()
                return null
            }

            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
                val u = request.url
                if (u.scheme == "http" || u.scheme == "https") return false
                if (u.scheme == "about" || u.scheme == "blob" || u.scheme == "data" || u.scheme == "javascript") return false
                try { startActivity(Intent(Intent.ACTION_VIEW, u).addCategory(Intent.CATEGORY_BROWSABLE)) } catch (e: Exception) { }
                return true
            }

            override fun onPageStarted(view: WebView, url: String, favicon: Bitmap?) {
                tabOf(view)?.let { it.url = url }
                if (view === currentTab?.web) { progress.visibility = View.VISIBLE; progress.progress = 5; showAddressFor(currentTab); updateChrome() }
            }

            override fun onPageFinished(view: WebView, url: String) {
                val t = tabOf(view) ?: return
                t.url = url
                val h = try { Uri.parse(url).host } catch (e: Exception) { null }
                if ((url.startsWith("http://") || url.startsWith("https://")) && h != null && h != Pages.HOST && !Blocker.isHaram(h) && !Blocker.isBadSearch(url))
                    Store.addHistory(view.title ?: "", url)
                if (view === currentTab?.web) { progress.visibility = View.INVISIBLE; showAddressFor(t); updateChrome() }
            }
        }
        web.webChromeClient = object : WebChromeClient() {
            override fun onProgressChanged(view: WebView, p: Int) {
                if (view === currentTab?.web) { progress.progress = p; progress.visibility = if (p in 1..99) View.VISIBLE else View.INVISIBLE; updateChrome() }
            }
            override fun onReceivedTitle(view: WebView, title: String?) { tabOf(view)?.title = title ?: "" }
            override fun onCreateWindow(view: WebView, isDialog: Boolean, isUserGesture: Boolean, resultMsg: android.os.Message): Boolean {
                val nw = createWebView(); val tab = Tab(nw); tabs.add(tab); content.addView(nw, 0, FrameLayout.LayoutParams(-1, -1))
                val tr = resultMsg.obj as WebView.WebViewTransport; tr.webView = nw; resultMsg.sendToTarget()
                select(tabs.size - 1); return true
            }
            override fun onCloseWindow(window: WebView) { val i = tabs.indexOfFirst { it.web === window }; if (i >= 0) closeTab(i) }
            override fun onJsAlert(view: WebView, url: String, message: String, result: JsResult): Boolean {
                AlertDialog.Builder(this@MainActivity).setMessage(message).setPositiveButton("ঠিক আছে") { _, _ -> result.confirm() }.setOnCancelListener { result.cancel() }.show(); return true
            }
            override fun onJsConfirm(view: WebView, url: String, message: String, result: JsResult): Boolean {
                AlertDialog.Builder(this@MainActivity).setMessage(message).setPositiveButton("ঠিক আছে") { _, _ -> result.confirm() }
                    .setNegativeButton("বাতিল") { _, _ -> result.cancel() }.setOnCancelListener { result.cancel() }.show(); return true
            }
            override fun onShowFileChooser(w: WebView, cb: ValueCallback<Array<Uri>>, params: FileChooserParams): Boolean {
                fileCb?.onReceiveValue(null); fileCb = cb
                return try { @Suppress("DEPRECATION") startActivityForResult(params.createIntent(), 77); true } catch (e: Exception) { fileCb = null; false }
            }
            override fun onShowCustomView(v: View, cb: CustomViewCallback) {
                if (customView != null) { cb.onCustomViewHidden(); return }
                customView = v; customCb = cb
                frame.addView(v, FrameLayout.LayoutParams(-1, -1))
                @Suppress("DEPRECATION")
                window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
            }
            override fun onHideCustomView() { hideCustomView() }
            override fun onConsoleMessage(m: ConsoleMessage?): Boolean = true
        }
        web.setFindListener { active, total, _ ->
            findCount.text = if (total == 0) (if (findBox.text.isEmpty()) "" else "0/0") else "${active + 1}/$total"
        }
        web.setDownloadListener { url, ua, cd, mime, _ ->
            try {
                val name = URLUtil.guessFileName(url, cd, mime)
                val r = DownloadManager.Request(Uri.parse(url))
                r.setMimeType(mime); r.addRequestHeader("User-Agent", ua)
                CookieManager.getInstance().getCookie(url)?.let { r.addRequestHeader("Cookie", it) }
                r.setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED)
                r.setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, name)
                (getSystemService(Context.DOWNLOAD_SERVICE) as DownloadManager).enqueue(r)
                Toast.makeText(this, "ডাউনলোড শুরু হয়েছে: $name", Toast.LENGTH_SHORT).show()
            } catch (e: Exception) { Toast.makeText(this, "ডাউনলোড করা যায়নি", Toast.LENGTH_SHORT).show() }
        }
        return web
    }

    private fun tabOf(v: WebView): Tab? = tabs.firstOrNull { it.web === v }

    private fun hideCustomView() {
        val v = customView ?: return
        frame.removeView(v); customView = null; customCb?.onCustomViewHidden(); customCb = null
        @Suppress("DEPRECATION")
        window.decorView.systemUiVisibility = if (dark) 0 else View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR
    }

    private fun blockedResponse(html: String) = WebResourceResponse("text/html", "utf-8", 403, "Blocked", emptyMap(), ByteArrayInputStream(html.toByteArray(Charsets.UTF_8)))
    private fun emptyResponse() = WebResourceResponse("text/plain", "utf-8", 204, "No Content", emptyMap(), ByteArrayInputStream(ByteArray(0)))

    // ---------------------------------------------------------------- messages from our own pages
    private fun reply(view: WebView, o: Any) { view.post { view.evaluateJavascript("window.__ibRecv($o)", null) } }

    private fun settingsJson(): JSONObject {
        val o = JSONObject(Store.settings.toString()); o.put("HasPin", Pin.has); o.put("ListSize", Blocker.listSize); return o
    }

    private fun handlePageMessage(view: WebView, message: WebMessageCompat) {
        val d = try { JSONObject(message.data ?: return) } catch (e: Exception) { return }
        when (d.optString("type")) {
            "getSettings" -> reply(view, settingsJson())
            "prayerTimes" -> d.optJSONObject("times")?.let { Azan.save(applicationContext, it) }
            "set" -> {
                val k = d.optString("key"); val v = d.opt("value")
                if (k == "Blocker" && v == false && Pin.has && !Pin.verify(d.optString("pin", null))) {
                    reply(view, JSONObject().put("pinResult", "bad")); reply(view, settingsJson()); return
                }
                if (k == "City") {
                    if (v is JSONObject) { Store.settings.put("CityName", v.optString("name")); Store.settings.put("CityLat", v.optDouble("lat")); Store.settings.put("CityLon", v.optDouble("lon")) }
                    else { Store.settings.put("CityName", ""); Store.settings.put("CityLat", 0.0); Store.settings.put("CityLon", 0.0) }
                } else if (v != null && v != JSONObject.NULL) Store.settings.put(k, v)
                Store.saveSettings()
                if (k == "Azan") Azan.schedule(applicationContext)
                if (k == "Theme") runOnUiThread { recreate() }
            }
            "setPin" -> {
                val ok = Pin.verify(d.optString("old", null)) && Pin.set(d.optString("pin"))
                reply(view, JSONObject().put("pinResult", if (ok) "set" else "bad")); reply(view, settingsJson())
            }
            "removePin" -> {
                val ok = Pin.verify(d.optString("pin", null)); if (ok) Pin.clear()
                reply(view, JSONObject().put("pinResult", if (ok) "removed" else "bad")); reply(view, settingsJson())
            }
            "search" -> runOnUiThread { navigate(Store.searchUrl(d.optString("q"))) }
            "go" -> runOnUiThread { val u = d.optString("url"); if (u.startsWith("http://") || u.startsWith("https://")) navigate(u) }
            "suggest" -> {
                val q = d.optString("q"); val id = d.optInt("id")
                Thread { reply(view, JSONObject().put("suggestions", Pages.suggestions(q)).put("id", id)) }.start()
            }
            "getHistory" -> reply(view, JSONObject().put("history", Store.recentHistory()))
            "deleteHistory" -> Store.deleteHistory(d.optString("url"))
            "clearHistory" -> Store.clearHistory()
            "getBookmarks" -> reply(view, JSONObject().put("bookmarks", Store.bookmarks))
            "deleteBookmark" -> { Store.deleteBookmark(d.optString("url")); runOnUiThread { updateChrome() } }
            "clearData" -> runOnUiThread {
                Store.clearHistory(); tabs.forEach { it.web.clearCache(true) }
                CookieManager.getInstance().removeAllCookies(null); android.webkit.WebStorage.getInstance().deleteAllData()
                reply(view, JSONObject().put("done", "clear"))
            }
        }
    }

    // ---------------------------------------------------------------- update check (APK is installed by hand)
    private fun checkForUpdate() {
        Thread {
            try {
                val c = java.net.URL("https://api.github.com/repos/advanceseoacademy/islamic-browser/releases/latest").openConnection()
                c.connectTimeout = 8000; c.readTimeout = 8000; c.setRequestProperty("User-Agent", "IslamicBrowser-Android")
                val latest = JSONObject(c.getInputStream().bufferedReader().readText()).optString("tag_name").removePrefix("v")
                if (latest.isNotEmpty() && newer(latest, versionName())) runOnUiThread {
                    if (isFinishing) return@runOnUiThread
                    AlertDialog.Builder(this).setTitle("নতুন সংস্করণ $latest").setMessage("Islamic Browser-এর নতুন ভার্সন পাওয়া গেছে। ডাউনলোড করবেন?")
                        .setPositiveButton("ডাউনলোড") { _, _ -> newTab("https://github.com/advanceseoacademy/islamic-browser/releases/latest/download/IslamicBrowser-android.apk") }
                        .setNegativeButton("পরে", null).show()
                }
            } catch (e: Exception) { }
        }.start()
    }

    private fun newer(a: String, b: String): Boolean {
        val x = a.split('.').map { it.toIntOrNull() ?: 0 }; val y = b.split('.').map { it.toIntOrNull() ?: 0 }
        for (i in 0 until maxOf(x.size, y.size)) { val p = x.getOrElse(i) { 0 }; val q = y.getOrElse(i) { 0 }; if (p != q) return p > q }
        return false
    }
}
