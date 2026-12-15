package com.sytra.app.service

import android.annotation.SuppressLint
import android.app.Activity
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.content.res.ColorStateList
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.PixelFormat
import android.graphics.Rect
import android.graphics.drawable.GradientDrawable
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.ImageReader
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.util.DisplayMetrics
import android.view.Gravity
import android.view.LayoutInflater
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.core.app.NotificationCompat
import androidx.core.content.IntentCompat
import com.sytra.app.MainActivity
import com.sytra.app.R
import com.sytra.app.data.AppStorage
import com.sytra.app.ocr.MlKitOcrHelper
import com.sytra.app.theme.ThemeManager
import com.sytra.app.translate.GoogleTranslateClient
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlin.math.abs

class FloatingBubbleService : Service() {

    companion object {
        const val EXTRA_RESULT_CODE = "result_code"
        const val EXTRA_RESULT_DATA = "result_data"
        const val ACTION_REFRESH_UI = "com.sytra.app.REFRESH_BUBBLE_UI"
        private const val ACTION_STOP = "com.sytra.app.STOP_BUBBLE"
        private const val CHANNEL_ID = "sytra_bubble_channel"
        private const val NOTIF_ID = 1001

        @Volatile
        var isRunning: Boolean = false
            private set

        fun createStartIntent(context: Context, resultCode: Int, data: Intent): Intent {
            return Intent(context, FloatingBubbleService::class.java).apply {
                putExtra(EXTRA_RESULT_CODE, resultCode)
                putExtra(EXTRA_RESULT_DATA, data)
            }
        }

        fun refreshUI(context: Context) {
            if (!isRunning) return
            val intent = Intent(context, FloatingBubbleService::class.java).apply {
                action = ACTION_REFRESH_UI
            }
            context.startService(intent)
        }
    }

    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private val mainHandler = Handler(Looper.getMainLooper())

    private lateinit var windowManager: WindowManager
    private var mediaProjection: MediaProjection? = null
    private var virtualDisplay: VirtualDisplay? = null
    private var vdWidth = 0
    private var vdHeight = 0
    private var vdDensity = 0

    private var bubbleContainer: LinearLayout? = null
    private var bubbleParams: WindowManager.LayoutParams? = null
    private var edgeHandleView: TextView? = null
    private var expandedPanel: LinearLayout? = null
    private var ocrBubbleBtn: TextView? = null
    private var dockArrowBtn: TextView? = null

    private var isDocked = true
    private var dockedOnLeft = true

    private var cropView: RegionCropView? = null
    private var resultOverlayView: View? = null
    private var isCapturing = false

    private val projectionCallback = object : MediaProjection.Callback() {
        override fun onStop() {
            mainHandler.post { stopSelf() }
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        windowManager = getSystemService(Context.WINDOW_SERVICE) as WindowManager
        createNotificationChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            stopSelf()
            return START_NOT_STICKY
        }

        if (intent?.action == ACTION_REFRESH_UI) {
            applyBubbleStyle()
            return START_NOT_STICKY
        }

        val notification = buildNotification()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            startForeground(
                NOTIF_ID,
                notification,
                ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION
            )
        } else {
            startForeground(NOTIF_ID, notification)
        }

        val resultCode = intent?.getIntExtra(EXTRA_RESULT_CODE, Activity.RESULT_CANCELED) ?: Activity.RESULT_CANCELED
        val resultData = intent?.let {
            IntentCompat.getParcelableExtra(it, EXTRA_RESULT_DATA, Intent::class.java)
        }

        if (mediaProjection == null) {
            if (resultCode != Activity.RESULT_OK || resultData == null) {
                stopSelf()
                return START_NOT_STICKY
            }

            val mpm = getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
            val proj = mpm.getMediaProjection(resultCode, resultData)
            if (proj == null) {
                stopSelf()
                return START_NOT_STICKY
            }

            proj.registerCallback(projectionCallback, mainHandler)
            mediaProjection = proj

            val (w, h, dpi) = getScreenMetrics()
            vdWidth = w
            vdHeight = h
            vdDensity = dpi

            virtualDisplay = proj.createVirtualDisplay(
                "SyTraCapture",
                w,
                h,
                dpi,
                DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,
                null,
                null,
                mainHandler
            )
        }

        if (bubbleContainer == null) {
            showBubble()
        }

        isRunning = true
        return START_NOT_STICKY
    }

    @SuppressLint("ClickableViewAccessibility", "RtlHardcoded")
    private fun showBubble() {
        val d = resources.displayMetrics.density
        val (_, screenH, _) = getScreenMetrics()

        val container = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        // ۱. زبانه جمع‌شده در کناره صفحه
        val edgeHandle = TextView(this).apply {
            layoutParams = LinearLayout.LayoutParams((28 * d).toInt(), (54 * d).toInt())
            text = "S›"
            textSize = 13f
            setTextColor(Color.WHITE)
            gravity = Gravity.CENTER
            typeface = android.graphics.Typeface.DEFAULT_BOLD
        }

        // ۲. پنل بازشده شامل دکمه ترجمه (S) و دکمه بازگشت به کناره (‹ / ›)
        val expanded = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            visibility = View.GONE
        }

        val ocrBtn = TextView(this).apply {
            val s = (46 * d).toInt()
            layoutParams = LinearLayout.LayoutParams(s, s)
            text = "S"
            textSize = 19f
            setTextColor(Color.WHITE)
            gravity = Gravity.CENTER
            typeface = android.graphics.Typeface.DEFAULT_BOLD
        }

        val dockBtn = TextView(this).apply {
            layoutParams = LinearLayout.LayoutParams((28 * d).toInt(), (36 * d).toInt()).apply {
                marginStart = (4 * d).toInt()
                marginEnd = (4 * d).toInt()
            }
            text = "‹"
            textSize = 18f
            setTextColor(Color.WHITE)
            gravity = Gravity.CENTER
            typeface = android.graphics.Typeface.DEFAULT_BOLD
        }

        expanded.addView(ocrBtn)
        expanded.addView(dockBtn)

        container.addView(edgeHandle)
        container.addView(expanded)

        val params = WindowManager.LayoutParams(
            WindowManager.LayoutParams.WRAP_CONTENT,
            WindowManager.LayoutParams.WRAP_CONTENT,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.LEFT
            x = 0
            y = (screenH * 0.35f).toInt()
        }

        // تاچ زبانه کناره: درگ عمودی در کناره یا کلیک برای بیرون آمدن
        edgeHandle.setOnTouchListener(createTouchHandler(
            allowHorizontal = false,
            onClick = { popOutFromEdge() }
        ))

        // تاچ دکمه S: درگ آزاد در کل صفحه یا کلیک برای انتخاب محدوده ترجمه
        ocrBtn.setOnTouchListener(createTouchHandler(
            allowHorizontal = true,
            onClick = {
                if (!isCapturing) openRegionCropOverlay()
            }
        ))

        // تاچ دکمه فلش: درگ آزاد یا کلیک برای برگشت به کناره صفحه
        dockBtn.setOnTouchListener(createTouchHandler(
            allowHorizontal = true,
            onClick = { dockToNearestEdge() }
        ))

        bubbleContainer = container
        bubbleParams = params
        edgeHandleView = edgeHandle
        expandedPanel = expanded
        ocrBubbleBtn = ocrBtn
        dockArrowBtn = dockBtn

        applyBubbleStyle()
        windowManager.addView(container, params)
    }

    @SuppressLint("ClickableViewAccessibility")
    private fun createTouchHandler(
        allowHorizontal: Boolean,
        onClick: () -> Unit
    ): View.OnTouchListener {
        var initX = 0
        var initY = 0
        var startRawX = 0f
        var startRawY = 0f
        var moved = false

        return View.OnTouchListener { _, event ->
            val p = bubbleParams ?: return@OnTouchListener false
            val c = bubbleContainer ?: return@OnTouchListener false

            when (event.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    initX = p.x
                    initY = p.y
                    startRawX = event.rawX
                    startRawY = event.rawY
                    moved = false
                    true
                }

                MotionEvent.ACTION_MOVE -> {
                    val dx = event.rawX - startRawX
                    val dy = event.rawY - startRawY
                    if (abs(dx) > 10 || abs(dy) > 10) {
                        moved = true
                        val (sw, sh, _) = getScreenMetrics()
                        if (allowHorizontal) {
                            p.x = (initX + dx.toInt()).coerceIn(0, (sw - c.width).coerceAtLeast(0))
                        }
                        p.y = (initY + dy.toInt()).coerceIn(0, (sh - c.height).coerceAtLeast(0))
                        try {
                            windowManager.updateViewLayout(c, p)
                        } catch (_: Exception) {
                        }
                    }
                    true
                }

                MotionEvent.ACTION_UP -> {
                    if (!moved) {
                        onClick()
                    }
                    true
                }

                else -> false
            }
        }
    }

    private fun popOutFromEdge() {
        val p = bubbleParams ?: return
        val c = bubbleContainer ?: return
        val d = resources.displayMetrics.density
        val (sw, _, _) = getScreenMetrics()

        isDocked = false
        edgeHandleView?.visibility = View.GONE
        expandedPanel?.visibility = View.VISIBLE

        // چیدمان دکمه S و فلش بر اساس چپ یا راست بودن
        expandedPanel?.removeAllViews()
        if (dockedOnLeft) {
            dockArrowBtn?.text = "‹"
            expandedPanel?.addView(ocrBubbleBtn)
            expandedPanel?.addView(dockArrowBtn)
            p.x = (18 * d).toInt()
        } else {
            dockArrowBtn?.text = "›"
            expandedPanel?.addView(dockArrowBtn)
            expandedPanel?.addView(ocrBubbleBtn)
            val estimatedW = (84 * d).toInt()
            p.x = (sw - estimatedW - (18 * d).toInt()).coerceAtLeast(0)
        }

        applyBubbleStyle()
        try {
            windowManager.updateViewLayout(c, p)
        } catch (_: Exception) {
        }
    }

    private fun dockToNearestEdge() {
        val p = bubbleParams ?: return
        val c = bubbleContainer ?: return
        val d = resources.displayMetrics.density
        val (sw, _, _) = getScreenMetrics()

        val centerX = p.x + (c.width / 2)
        dockedOnLeft = centerX < (sw / 2)
        isDocked = true

        expandedPanel?.visibility = View.GONE
        edgeHandleView?.visibility = View.VISIBLE

        if (dockedOnLeft) {
            edgeHandleView?.text = "S›"
            p.x = 0
        } else {
            edgeHandleView?.text = "‹S"
            p.x = (sw - (28 * d).toInt()).coerceAtLeast(0)
        }

        applyBubbleStyle()
        try {
            windowManager.updateViewLayout(c, p)
        } catch (_: Exception) {
        }
    }

    private fun applyBubbleStyle() {
        val settings = AppStorage(this).settings
        val palette = ThemeManager.current(this)
        val alphaFloat = settings.bubbleOpacity.coerceIn(20, 100) / 100f
        val d = resources.displayMetrics.density

        bubbleContainer?.alpha = alphaFloat

        // استایل زبانه کناره
        val edgeBg = GradientDrawable().apply {
            setColor(palette.accent)
            setStroke((1.5f * d).toInt().coerceAtLeast(1), Color.WHITE)
            val r = 18f * d
            cornerRadii = if (dockedOnLeft) {
                floatArrayOf(0f, 0f, r, r, r, r, 0f, 0f)
            } else {
                floatArrayOf(r, r, 0f, 0f, 0f, 0f, r, r)
            }
        }
        edgeHandleView?.background = edgeBg

        // استایل دکمه اصلی S
        val circleBg = GradientDrawable().apply {
            shape = GradientDrawable.OVAL
            setColor(palette.accent)
            setStroke((2 * d).toInt().coerceAtLeast(1), Color.WHITE)
        }
        ocrBubbleBtn?.background = circleBg

        // استایل دکمه کوچک فلش
        val arrowBg = GradientDrawable().apply {
            setColor(palette.cardBg)
            setStroke((1 * d).toInt().coerceAtLeast(1), palette.border)
            cornerRadius = 14f * d
        }
        dockArrowBtn?.background = arrowBg
        dockArrowBtn?.setTextColor(palette.textPrimary)
    }

    private fun openRegionCropOverlay() {
        if (cropView != null || resultOverlayView != null) return

        bubbleContainer?.visibility = View.GONE

        val view = RegionCropView(
            context = this,
            onRegionSelected = { cropRect ->
                removeCropOverlay()
                serviceScope.launch {
                    captureCropAndTranslate(cropRect)
                }
            },
            onCancelled = {
                removeCropOverlay()
                bubbleContainer?.visibility = View.VISIBLE
            }
        )

        val params = WindowManager.LayoutParams(
            WindowManager.LayoutParams.MATCH_PARENT,
            WindowManager.LayoutParams.MATCH_PARENT,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                    WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                    WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            PixelFormat.TRANSLUCENT
        ).apply {
            windowAnimations = 0
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
                layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
            }
        }

        cropView = view
        windowManager.addView(view, params)
    }

    private fun removeCropOverlay() {
        cropView?.let {
            try {
                windowManager.removeViewImmediate(it)
            } catch (_: Exception) {
            }
            cropView = null
        }
    }

    private suspend fun captureCropAndTranslate(cropRect: Rect) {
        isCapturing = true
        try {
            delay(80)

            val croppedBitmap = captureSingleFrameAndCrop(cropRect)
            if (croppedBitmap == null) {
                Toast.makeText(this, "Could not capture screen.", Toast.LENGTH_SHORT).show()
                bubbleContainer?.visibility = View.VISIBLE
                return
            }

            showResultOverlay("Extracting text (OCR)...", "")

            val extractedText = try {
                MlKitOcrHelper.recognizeBitmap(croppedBitmap)
            } finally {
                croppedBitmap.recycle()
            }

            if (extractedText.isBlank()) {
                updateResultOverlay("OCR", "No English text detected in selected area.", null, "")
                return
            }

            updateResultOverlay("TRANSLATING", "Translating...", null, extractedText)

            val storage = AppStorage(this)
            val result = GoogleTranslateClient.translate(
                extractedText,
                storage.settings.sourceLanguage,
                storage.settings.targetLanguage
            )

            if (!result.isSuccess) {
                updateResultOverlay("ERROR", result.errorMessage ?: "Translation failed.", null, extractedText)
                return
            }

            val badge = "${result.detectedSourceLanguage.uppercase()} → ${storage.settings.targetLanguage.uppercase()}"
            val dict = if (result.dictionaryEntries.isNotEmpty()) {
                result.dictionaryEntries.joinToString("\n") {
                    "${it.partOfSpeech}: ${it.meanings.joinToString("، ")}"
                }
            } else {
                null
            }

            updateResultOverlay(badge, result.translatedText, dict, extractedText)
            storage.addHistory(
                extractedText,
                result.translatedText,
                result.detectedSourceLanguage,
                storage.settings.targetLanguage
            )
        } catch (e: Exception) {
            Toast.makeText(this, "Error: ${e.localizedMessage}", Toast.LENGTH_SHORT).show()
            closeResultOverlay()
        } finally {
            isCapturing = false
        }
    }

    @SuppressLint("WrongConstant")
    private suspend fun captureSingleFrameAndCrop(cropRect: Rect): Bitmap? = withContext(Dispatchers.Default) {
        val vd = virtualDisplay ?: return@withContext null
        val (w, h, dpi) = getScreenMetrics()

        if (w != vdWidth || h != vdHeight) {
            vdWidth = w
            vdHeight = h
            vdDensity = dpi
            vd.resize(w, h, dpi)
        }

        val reader = ImageReader.newInstance(w, h, PixelFormat.RGBA_8888, 2)
        try {
            vd.setSurface(reader.surface)

            var image = reader.acquireLatestImage()
            var attempts = 0
            while (image == null && attempts < 25) {
                delay(25)
                image = reader.acquireLatestImage()
                attempts++
            }

            vd.setSurface(null)

            if (image == null) return@withContext null

            image.use { img ->
                val plane = img.planes[0]
                val buffer = plane.buffer
                val pixelStride = plane.pixelStride
                val rowStride = plane.rowStride
                val rowPadding = rowStride - pixelStride * w
                val paddedWidth = w + rowPadding / pixelStride

                val fullBmp = Bitmap.createBitmap(paddedWidth, h, Bitmap.Config.ARGB_8888)
                fullBmp.copyPixelsFromBuffer(buffer)

                return@withContext try {
                    val left = cropRect.left.coerceIn(0, w - 1)
                    val top = cropRect.top.coerceIn(0, h - 1)
                    val right = cropRect.right.coerceIn(left + 1, w)
                    val bottom = cropRect.bottom.coerceIn(top + 1, h)
                    Bitmap.createBitmap(fullBmp, left, top, right - left, bottom - top)
                } finally {
                    fullBmp.recycle()
                }
            }
        } finally {
            try {
                vd.setSurface(null)
            } catch (_: Exception) {
            }
            reader.close()
        }
    }

    private fun showResultOverlay(initialMessage: String, originalText: String) {
        closeResultOverlay(restoreBubble = false)

        val palette = ThemeManager.current(this)
        val view = LayoutInflater.from(this).inflate(R.layout.overlay_floating_result, null)
        val closeBtn = view.findViewById<Button>(R.id.overlayCloseBtn)
        val copyBtn = view.findViewById<Button>(R.id.overlayCopyBtn)
        val originalBtn = view.findViewById<Button>(R.id.overlayOriginalBtn)
        val outputTv = view.findViewById<TextView>(R.id.overlayOutputText)
        val dictTv = view.findViewById<TextView>(R.id.overlayDictText)
        val originalTv = view.findViewById<TextView>(R.id.overlayOriginalText)
        val langBadge = view.findViewById<TextView>(R.id.overlayLangBadge)
        val card = view.findViewById<LinearLayout>(R.id.overlayCard)

        // اعمال تم انتخاب‌شده روی کارت شناور
        card.background = ThemeManager.cardDrawable(this, palette)
        outputTv.background = ThemeManager.inputDrawable(this, palette)
        dictTv.background = ThemeManager.inputDrawable(this, palette)
        originalTv.background = ThemeManager.inputDrawable(this, palette)

        outputTv.setTextColor(palette.textPrimary)
        dictTv.setTextColor(palette.textPrimary)
        originalTv.setTextColor(palette.textSecondary)
        langBadge.setTextColor(palette.accent)
        copyBtn.backgroundTintList = ColorStateList.valueOf(palette.accent)
        originalBtn.backgroundTintList = ColorStateList.valueOf(palette.btnSecondary)
        originalBtn.setTextColor(palette.textPrimary)
        closeBtn.backgroundTintList = ColorStateList.valueOf(palette.btnSecondary)
        closeBtn.setTextColor(palette.textSecondary)

        outputTv.text = initialMessage
        originalTv.text = originalText

        view.setOnClickListener { closeResultOverlay() }
        card.setOnClickListener { }
        closeBtn.setOnClickListener { closeResultOverlay() }

        copyBtn.setOnClickListener {
            val txt = outputTv.text.toString()
            if (txt.isNotBlank()) {
                val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                cm.setPrimaryClip(ClipData.newPlainText("SyTra", txt))
                Toast.makeText(this, "Copied!", Toast.LENGTH_SHORT).show()
            }
        }

        originalBtn.setOnClickListener {
            val isVisible = originalTv.visibility == View.VISIBLE
            originalTv.visibility = if (isVisible) View.GONE else View.VISIBLE
            originalBtn.text = if (isVisible) "Original" else "Hide"
        }

        val params = WindowManager.LayoutParams(
            WindowManager.LayoutParams.MATCH_PARENT,
            WindowManager.LayoutParams.MATCH_PARENT,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE,
            PixelFormat.TRANSLUCENT
        )

        resultOverlayView = view
        windowManager.addView(view, params)
    }

    private fun updateResultOverlay(
        badge: String,
        translated: String,
        dictText: String?,
        originalText: String
    ) {
        val view = resultOverlayView ?: return
        view.findViewById<TextView>(R.id.overlayLangBadge).text = badge
        view.findViewById<TextView>(R.id.overlayOutputText).text = translated
        view.findViewById<TextView>(R.id.overlayOriginalText).text = originalText

        val dictTv = view.findViewById<TextView>(R.id.overlayDictText)
        if (!dictText.isNullOrBlank()) {
            dictTv.text = dictText
            dictTv.visibility = View.VISIBLE
        } else {
            dictTv.visibility = View.GONE
        }
    }

    private fun closeResultOverlay(restoreBubble: Boolean = true) {
        resultOverlayView?.let {
            try {
                windowManager.removeViewImmediate(it)
            } catch (_: Exception) {
            }
            resultOverlayView = null
        }
        if (restoreBubble) {
            bubbleContainer?.visibility = View.VISIBLE
        }
    }

    private fun getScreenMetrics(): Triple<Int, Int, Int> {
        val dpi = resources.displayMetrics.densityDpi
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            val bounds = windowManager.maximumWindowMetrics.bounds
            Triple(bounds.width().coerceAtLeast(1), bounds.height().coerceAtLeast(1), dpi)
        } else {
            val dm = DisplayMetrics()
            @Suppress("DEPRECATION")
            windowManager.defaultDisplay.getRealMetrics(dm)
            Triple(dm.widthPixels.coerceAtLeast(1), dm.heightPixels.coerceAtLeast(1), dpi)
        }
    }

    private fun createNotificationChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val channel = NotificationChannel(
                CHANNEL_ID,
                "SyTra Floating Translator",
                NotificationManager.IMPORTANCE_LOW
            )
            val nm = getSystemService(NotificationManager::class.java)
            nm.createNotificationChannel(channel)
        }
    }

    private fun buildNotification(): Notification {
        val openIntent = PendingIntent.getActivity(
            this,
            0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val stopIntent = PendingIntent.getService(
            this,
            1,
            Intent(this, FloatingBubbleService::class.java).apply { action = ACTION_STOP },
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(android.R.drawable.ic_menu_search)
            .setContentTitle("SyTra Floating Bubble Active")
            .setContentText("Tap the edge tab to open the bubble")
            .setOngoing(true)
            .setContentIntent(openIntent)
            .addAction(android.R.drawable.ic_menu_close_clear_cancel, "Stop", stopIntent)
            .build()
    }

    override fun onDestroy() {
        isRunning = false
        serviceScope.cancel()
        removeCropOverlay()
        closeResultOverlay(restoreBubble = false)

        bubbleContainer?.let {
            try {
                windowManager.removeViewImmediate(it)
            } catch (_: Exception) {
            }
            bubbleContainer = null
        }

        try {
            virtualDisplay?.release()
        } catch (_: Exception) {
        }
        virtualDisplay = null

        try {
            mediaProjection?.unregisterCallback(projectionCallback)
            mediaProjection?.stop()
        } catch (_: Exception) {
        }
        mediaProjection = null

        super.onDestroy()
    }
}