package app.islamicbrowser

import android.app.AlarmManager
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.media.AudioAttributes
import android.media.RingtoneManager
import android.os.Build
import androidx.core.app.NotificationCompat
import org.json.JSONObject
import java.util.Calendar

/** Prayer-time notifications. The home page fetches the times and sends them here; we keep the times of day
 *  and schedule alarms for the next week, so notifications keep coming even if the app isn't opened. */
object Azan {
    private const val CH = "azan"
    private const val PREFS = "azan"
    val names = linkedMapOf("Fajr" to "ফজর", "Dhuhr" to "যোহর", "Asr" to "আসর", "Maghrib" to "মাগরিব", "Isha" to "এশা")

    fun save(ctx: Context, times: JSONObject) {
        ctx.getSharedPreferences(PREFS, 0).edit().putString("times", times.toString()).apply()
        schedule(ctx)
    }

    private fun enabled(ctx: Context): Boolean { Store.init(ctx); return Store.settings.optBoolean("Azan", true) }

    private fun pi(ctx: Context, code: Int, key: String) = PendingIntent.getBroadcast(
        ctx, code, Intent(ctx, AzanReceiver::class.java).putExtra("prayer", key),
        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)

    fun schedule(ctx: Context) {
        val am = ctx.getSystemService(Context.ALARM_SERVICE) as AlarmManager
        val raw = ctx.getSharedPreferences(PREFS, 0).getString("times", null) ?: return
        val times = try { JSONObject(raw) } catch (e: Exception) { return }
        val on = enabled(ctx)
        val exact = Build.VERSION.SDK_INT < Build.VERSION_CODES.S || am.canScheduleExactAlarms()
        val now = System.currentTimeMillis()
        names.keys.forEachIndexed { idx, key ->
            val hm = times.optString(key).split(":")
            val h = hm.getOrNull(0)?.trim()?.toIntOrNull(); val m = hm.getOrNull(1)?.trim()?.take(2)?.toIntOrNull()
            for (day in 0 until 7) {
                val code = idx * 10 + day
                val p = pi(ctx, code, key)
                am.cancel(p)
                if (!on || h == null || m == null) continue
                val c = Calendar.getInstance().apply { add(Calendar.DAY_OF_YEAR, day); set(Calendar.HOUR_OF_DAY, h); set(Calendar.MINUTE, m); set(Calendar.SECOND, 0); set(Calendar.MILLISECOND, 0) }
                if (c.timeInMillis <= now) continue
                try {
                    if (exact) am.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, c.timeInMillis, p)
                    else am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, c.timeInMillis, p)
                } catch (e: SecurityException) { am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, c.timeInMillis, p) }
            }
        }
    }

    fun notify(ctx: Context, key: String) {
        if (!enabled(ctx)) return
        val nm = ctx.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        val sound = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && nm.getNotificationChannel(CH) == null) {
            val ch = NotificationChannel(CH, "নামাজের সময়", NotificationManager.IMPORTANCE_HIGH)
            ch.description = "প্রতি ওয়াক্তের নামাজের সময় হলে জানায়"
            ch.setSound(sound, AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_NOTIFICATION).build())
            nm.createNotificationChannel(ch)
        }
        val open = PendingIntent.getActivity(ctx, 0, Intent(ctx, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
        val name = names[key] ?: return
        val n = NotificationCompat.Builder(ctx, CH)
            .setSmallIcon(android.R.drawable.ic_lock_idle_alarm)
            .setContentTitle("🕌 $name এর সময় হয়েছে")
            .setContentText("চলুন নামাজ আদায় করি। আল্লাহু আকবার!")
            .setPriority(NotificationCompat.PRIORITY_HIGH).setCategory(NotificationCompat.CATEGORY_REMINDER)
            .setAutoCancel(true).setContentIntent(open).setSound(sound).build()
        nm.notify(key.hashCode(), n)
    }
}

class AzanReceiver : BroadcastReceiver() {
    override fun onReceive(ctx: Context, i: Intent) {
        Azan.notify(ctx, i.getStringExtra("prayer") ?: return)
        Azan.schedule(ctx)          // top up the coming week
    }
}

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(ctx: Context, i: Intent) { Azan.schedule(ctx) }
}
