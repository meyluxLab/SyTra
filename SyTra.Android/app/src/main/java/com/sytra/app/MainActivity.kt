package com.sytra.app

import android.Manifest
import android.app.Activity
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.res.ColorStateList
import android.graphics.BitmapFactory
import android.graphics.Color
import android.media.projection.MediaProjectionManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.view.Gravity
import android.view.View
import android.widget.AdapterView
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.CheckBox
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.SeekBar
import android.widget.Spinner
import android.widget.TextView
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
import androidx.lifecycle.lifecycleScope
import com.sytra.app.data.AppStorage
import com.sytra.app.ocr.MlKitOcrHelper
import com.sytra.app.service.FloatingBubbleService
import com.sytra.app.theme.SyThemePalette
import com.sytra.app.theme.ThemeManager
import com.sytra.app.translate.GoogleTranslateClient
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class MainActivity : AppCompatActivity() {

    private lateinit var storage: AppStorage
    private lateinit var palette: SyThemePalette
    private var currentTab = "Translate"
    private var isInitializingUI = true

    private lateinit var mainRoot: LinearLayout
    private lateinit var appTitleText: TextView
    private lateinit var appTagText: TextView
    private lateinit var statusBadge: TextView
    private lateinit var tabContainer: LinearLayout
    private lateinit var tabTranslateBtn: Button
    private lateinit var tabHistoryBtn: Button
    private lateinit var tabSettingsBtn: Button

    private lateinit var translatePanel: ScrollView
    private lateinit var historyPanel: LinearLayout
    private lateinit var settingsPanel: ScrollView

    private lateinit var bubbleCard: LinearLayout
    private lateinit var sourceCard: LinearLayout
    private lateinit var outputCard: LinearLayout
    private lateinit var themeCard: LinearLayout
    private lateinit var opacityCard: LinearLayout
    private lateinit var behaviorCard: LinearLayout

    private lateinit var bubbleHeaderLabel: TextView
    private lateinit var bubbleStatusText: TextView
    private lateinit var toggleBubbleBtn: Button

    private lateinit var sourceHeaderLabel: TextView
    private lateinit var inputEditText: EditText
    private lateinit var translateBtn: Button
    private lateinit var galleryOcrBtn: Button
    private lateinit var clearBtn: Button

    private lateinit var outputHeaderLabel: TextView
    private lateinit var copyBtn: Button
    private lateinit var outputTextView: TextView
    private lateinit var dictHeaderText: TextView
    private lateinit var dictTextView: TextView

    private lateinit var historyContainer: LinearLayout
    private lateinit var clearHistoryBtn: Button

    private lateinit var themeTitleLabel: TextView
    private lateinit var themeSpinner: Spinner
    private lateinit var opacityLabelText: TextView
    private lateinit var opacitySeekBar: SeekBar
    private lateinit var behaviorTitleLabel: TextView
    private lateinit var saveHistoryCheck: CheckBox

    private val pickImageLauncher = registerForActivityResult(ActivityResultContracts.GetContent()) { uri: Uri? ->
        if (uri != null) processImageUri(uri)
    }

    private val overlayPermissionLauncher = registerForActivityResult(
        ActivityResultContracts.StartActivityForResult()
    ) {
        if (Settings.canDrawOverlays(this)) {
            proceedToNotificationAndCapturePermission()
        } else {
            Toast.makeText(this, "Overlay permission is required.", Toast.LENGTH_SHORT).show()
        }
    }

    private val notificationPermissionLauncher = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) {
        requestScreenCapturePermission()
    }

    private val screenCaptureLauncher = registerForActivityResult(
        ActivityResultContracts.StartActivityForResult()
    ) { result ->
        if (result.resultCode == Activity.RESULT_OK && result.data != null) {
            val serviceIntent = FloatingBubbleService.createStartIntent(
                this,
                result.resultCode,
                result.data!!
            )
            ContextCompat.startForegroundService(this, serviceIntent)
            updateBubbleButtonUI(true)
            moveTaskToBack(true)
        } else {
            Toast.makeText(this, "Screen capture permission denied.", Toast.LENGTH_SHORT).show()
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        mainRoot = findViewById(R.id.mainRoot)
        val basePad = (16 * resources.displayMetrics.density).toInt()
        ViewCompat.setOnApplyWindowInsetsListener(mainRoot) { v, insets ->
            val bars = insets.getInsets(WindowInsetsCompat.Type.systemBars())
            v.setPadding(
                bars.left + basePad,
                bars.top + basePad,
                bars.right + basePad,
                bars.bottom + basePad
            )
            insets
        }

        storage = AppStorage(this)
        bindViews()
        setupThemeSpinner()
        setupListeners()
        applyCurrentTheme()
        switchTab("Translate")
        isInitializingUI = false
    }

    override fun onResume() {
        super.onResume()
        updateBubbleButtonUI(FloatingBubbleService.isRunning)
    }

    private fun bindViews() {
        appTitleText = findViewById(R.id.appTitleText)
        appTagText = findViewById(R.id.appTagText)
        statusBadge = findViewById(R.id.statusBadge)
        tabContainer = findViewById(R.id.tabContainer)
        tabTranslateBtn = findViewById(R.id.tabTranslateBtn)
        tabHistoryBtn = findViewById(R.id.tabHistoryBtn)
        tabSettingsBtn = findViewById(R.id.tabSettingsBtn)

        translatePanel = findViewById(R.id.translatePanel)
        historyPanel = findViewById(R.id.historyPanel)
        settingsPanel = findViewById(R.id.settingsPanel)

        bubbleCard = findViewById(R.id.bubbleCard)
        sourceCard = findViewById(R.id.sourceCard)
        outputCard = findViewById(R.id.outputCard)
        themeCard = findViewById(R.id.themeCard)
        opacityCard = findViewById(R.id.opacityCard)
        behaviorCard = findViewById(R.id.behaviorCard)

        bubbleHeaderLabel = findViewById(R.id.bubbleHeaderLabel)
        bubbleStatusText = findViewById(R.id.bubbleStatusText)
        toggleBubbleBtn = findViewById(R.id.toggleBubbleBtn)

        sourceHeaderLabel = findViewById(R.id.sourceHeaderLabel)
        inputEditText = findViewById(R.id.inputEditText)
        translateBtn = findViewById(R.id.translateBtn)
        galleryOcrBtn = findViewById(R.id.galleryOcrBtn)
        clearBtn = findViewById(R.id.clearBtn)

        outputHeaderLabel = findViewById(R.id.outputHeaderLabel)
        copyBtn = findViewById(R.id.copyBtn)
        outputTextView = findViewById(R.id.outputTextView)
        dictHeaderText = findViewById(R.id.dictHeaderText)
        dictTextView = findViewById(R.id.dictTextView)

        historyContainer = findViewById(R.id.historyContainer)
        clearHistoryBtn = findViewById(R.id.clearHistoryBtn)

        themeTitleLabel = findViewById(R.id.themeTitleLabel)
        themeSpinner = findViewById(R.id.themeSpinner)
        opacityLabelText = findViewById(R.id.opacityLabelText)
        opacitySeekBar = findViewById(R.id.opacitySeekBar)
        behaviorTitleLabel = findViewById(R.id.behaviorTitleLabel)
        saveHistoryCheck = findViewById(R.id.saveHistoryCheck)

        saveHistoryCheck.isChecked = storage.settings.saveHistory
        val op = storage.settings.bubbleOpacity.coerceIn(20, 100)
        opacitySeekBar.progress = op - 20
        opacityLabelText.text = "BUBBLE OPACITY: $op%"
    }

    private fun setupThemeSpinner() {
        val adapter = ArrayAdapter(this, android.R.layout.simple_spinner_item, ThemeManager.themeNames)
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item)
        themeSpinner.adapter = adapter
        val idx = ThemeManager.themeNames.indexOf(storage.settings.theme).coerceAtLeast(0)
        themeSpinner.setSelection(idx, false)
    }

    private fun setupListeners() {
        tabTranslateBtn.setOnClickListener { switchTab("Translate") }
        tabHistoryBtn.setOnClickListener { switchTab("History") }
        tabSettingsBtn.setOnClickListener { switchTab("Settings") }

        toggleBubbleBtn.setOnClickListener {
            if (FloatingBubbleService.isRunning) {
                stopService(Intent(this, FloatingBubbleService::class.java))
                updateBubbleButtonUI(false)
            } else {
                startBubbleFlow()
            }
        }

        translateBtn.setOnClickListener { performTranslation() }
        galleryOcrBtn.setOnClickListener { pickImageLauncher.launch("image/*") }

        clearBtn.setOnClickListener {
            inputEditText.text.clear()
            outputTextView.text = ""
            dictHeaderText.visibility = View.GONE
            dictTextView.visibility = View.GONE
            statusBadge.text = "Ready ✓"
        }

        copyBtn.setOnClickListener {
            val txt = outputTextView.text.toString()
            if (txt.isNotBlank()) {
                copyToClipboard(txt)
                Toast.makeText(this, "Copied!", Toast.LENGTH_SHORT).show()
            }
        }

        clearHistoryBtn.setOnClickListener {
            storage.clearHistory()
            refreshHistory()
        }

        saveHistoryCheck.setOnCheckedChangeListener { _, isChecked ->
            storage.settings.saveHistory = isChecked
            storage.save()
        }

        themeSpinner.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: AdapterView<*>?, view: View?, position: Int, id: Long) {
                if (isInitializingUI) return
                val selected = ThemeManager.themeNames[position]
                storage.settings.theme = selected
                storage.save()
                applyCurrentTheme()
                FloatingBubbleService.refreshUI(this@MainActivity)
            }

            override fun onNothingSelected(parent: AdapterView<*>?) {}
        }

        opacitySeekBar.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(seekBar: SeekBar?, progress: Int, fromUser: Boolean) {
                val value = (progress + 20).coerceIn(20, 100)
                opacityLabelText.text = "BUBBLE OPACITY: $value%"
                if (fromUser) {
                    storage.settings.bubbleOpacity = value
                    storage.save()
                    FloatingBubbleService.refreshUI(this@MainActivity)
                }
            }

            override fun onStartTrackingTouch(seekBar: SeekBar?) {}
            override fun onStopTrackingTouch(seekBar: SeekBar?) {}
        })
    }

    private fun applyCurrentTheme() {
        palette = ThemeManager.current(this)
        ThemeManager.applySystemBars(this, palette)

        mainRoot.setBackgroundColor(palette.appBg)
        appTitleText.setTextColor(palette.textPrimary)
        appTagText.setTextColor(palette.accent)
        statusBadge.background = ThemeManager.inputDrawable(this, palette)
        statusBadge.setTextColor(palette.accent)

        tabContainer.background = ThemeManager.cardDrawable(this, palette)
        bubbleCard.background = ThemeManager.cardDrawable(this, palette)
        sourceCard.background = ThemeManager.cardDrawable(this, palette)
        outputCard.background = ThemeManager.cardDrawable(this, palette)
        themeCard.background = ThemeManager.cardDrawable(this, palette)
        opacityCard.background = ThemeManager.cardDrawable(this, palette)
        behaviorCard.background = ThemeManager.cardDrawable(this, palette)

        bubbleHeaderLabel.setTextColor(palette.accent)
        bubbleStatusText.setTextColor(palette.textSecondary)

        sourceHeaderLabel.setTextColor(palette.textSecondary)
        inputEditText.background = ThemeManager.inputDrawable(this, palette)
        inputEditText.setTextColor(palette.textPrimary)
        inputEditText.setHintTextColor(palette.textSecondary)

        translateBtn.backgroundTintList = ColorStateList.valueOf(palette.accent)
        galleryOcrBtn.backgroundTintList = ColorStateList.valueOf(palette.btnSecondary)
        galleryOcrBtn.setTextColor(palette.textPrimary)
        clearBtn.backgroundTintList = ColorStateList.valueOf(palette.btnSecondary)
        clearBtn.setTextColor(palette.danger)

        outputHeaderLabel.setTextColor(palette.textSecondary)
        copyBtn.backgroundTintList = ColorStateList.valueOf(palette.btnSecondary)
        copyBtn.setTextColor(palette.textPrimary)
        outputTextView.background = ThemeManager.inputDrawable(this, palette)
        outputTextView.setTextColor(palette.textPrimary)
        dictHeaderText.setTextColor(palette.accent)
        dictTextView.background = ThemeManager.inputDrawable(this, palette)
        dictTextView.setTextColor(palette.textPrimary)

        clearHistoryBtn.backgroundTintList = ColorStateList.valueOf(palette.danger)
        themeTitleLabel.setTextColor(palette.textSecondary)
        themeSpinner.background = ThemeManager.inputDrawable(this, palette)
        opacityLabelText.setTextColor(palette.textSecondary)
        behaviorTitleLabel.setTextColor(palette.textSecondary)
        saveHistoryCheck.setTextColor(palette.textPrimary)
        saveHistoryCheck.buttonTintList = ColorStateList.valueOf(palette.accent)

        updateBubbleButtonUI(FloatingBubbleService.isRunning)
        switchTab(currentTab)
    }

    private fun startBubbleFlow() {
        if (!Settings.canDrawOverlays(this)) {
            Toast.makeText(this, "Allow 'Display over other apps' for SyTra", Toast.LENGTH_LONG).show()
            val intent = Intent(
                Settings.ACTION_MANAGE_OVERLAY_PERMISSION,
                Uri.parse("package:$packageName")
            )
            overlayPermissionLauncher.launch(intent)
            return
        }
        proceedToNotificationAndCapturePermission()
    }

    private fun proceedToNotificationAndCapturePermission() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            val granted = ContextCompat.checkSelfPermission(
                this,
                Manifest.permission.POST_NOTIFICATIONS
            ) == PackageManager.PERMISSION_GRANTED

            if (!granted) {
                notificationPermissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                return
            }
        }
        requestScreenCapturePermission()
    }

    private fun requestScreenCapturePermission() {
        val mpm = getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        screenCaptureLauncher.launch(mpm.createScreenCaptureIntent())
    }

    private fun updateBubbleButtonUI(running: Boolean) {
        if (!::palette.isInitialized) return
        if (running) {
            toggleBubbleBtn.text = "Stop Bubble"
            toggleBubbleBtn.backgroundTintList = ColorStateList.valueOf(palette.danger)
            bubbleStatusText.text = "Bubble active on screen"
        } else {
            toggleBubbleBtn.text = "Start Bubble"
            toggleBubbleBtn.backgroundTintList = ColorStateList.valueOf(palette.accent)
            bubbleStatusText.text = "Translate any screen area"
        }
    }

    private fun switchTab(tab: String) {
        currentTab = tab
        translatePanel.visibility = if (tab == "Translate") View.VISIBLE else View.GONE
        historyPanel.visibility = if (tab == "History") View.VISIBLE else View.GONE
        settingsPanel.visibility = if (tab == "Settings") View.VISIBLE else View.GONE

        tabTranslateBtn.backgroundTintList = ColorStateList.valueOf(if (tab == "Translate") palette.accent else palette.cardBg)
        tabTranslateBtn.setTextColor(if (tab == "Translate") Color.WHITE else palette.textSecondary)

        tabHistoryBtn.backgroundTintList = ColorStateList.valueOf(if (tab == "History") palette.accent else palette.cardBg)
        tabHistoryBtn.setTextColor(if (tab == "History") Color.WHITE else palette.textSecondary)

        tabSettingsBtn.backgroundTintList = ColorStateList.valueOf(if (tab == "Settings") palette.accent else palette.cardBg)
        tabSettingsBtn.setTextColor(if (tab == "Settings") Color.WHITE else palette.textSecondary)

        if (tab == "History") refreshHistory()
    }

    private fun performTranslation() {
        val text = inputEditText.text.toString().trim()
        if (text.isEmpty()) {
            statusBadge.text = "Empty"
            return
        }

        translateBtn.isEnabled = false
        statusBadge.text = "Translating..."

        lifecycleScope.launch {
            val result = GoogleTranslateClient.translate(
                text,
                storage.settings.sourceLanguage,
                storage.settings.targetLanguage
            )

            translateBtn.isEnabled = true

            if (!result.isSuccess) {
                outputTextView.text = result.errorMessage ?: "Error"
                dictHeaderText.visibility = View.GONE
                dictTextView.visibility = View.GONE
                statusBadge.text = "Error"
                return@launch
            }

            outputTextView.text = result.translatedText

            if (result.dictionaryEntries.isNotEmpty()) {
                val dictText = result.dictionaryEntries.joinToString("\n") { entry ->
                    "${entry.partOfSpeech}: ${entry.meanings.joinToString("، ")}"
                }
                dictTextView.text = dictText
                dictHeaderText.visibility = View.VISIBLE
                dictTextView.visibility = View.VISIBLE
            } else {
                dictHeaderText.visibility = View.GONE
                dictTextView.visibility = View.GONE
            }

            storage.addHistory(
                text,
                result.translatedText,
                result.detectedSourceLanguage,
                storage.settings.targetLanguage
            )
            statusBadge.text = if (result.fromCache) "Cached ✓" else "Done ✓"
        }
    }

    private fun processImageUri(uri: Uri) {
        statusBadge.text = "OCR..."
        lifecycleScope.launch {
            try {
                val bitmap = withContext(Dispatchers.IO) {
                    contentResolver.openInputStream(uri)?.use { stream ->
                        BitmapFactory.decodeStream(stream)
                    }
                }

                if (bitmap == null) {
                    statusBadge.text = "Invalid image"
                    return@launch
                }

                val extracted = try {
                    MlKitOcrHelper.recognizeBitmap(bitmap)
                } finally {
                    bitmap.recycle()
                }

                if (extracted.isBlank()) {
                    statusBadge.text = "No text"
                    Toast.makeText(this@MainActivity, "No text detected in image.", Toast.LENGTH_SHORT).show()
                    return@launch
                }

                inputEditText.setText(extracted)
                performTranslation()
            } catch (e: Exception) {
                statusBadge.text = "OCR Error"
                Toast.makeText(this@MainActivity, "Error: ${e.message}", Toast.LENGTH_SHORT).show()
            }
        }
    }

    private fun refreshHistory() {
        storage = AppStorage(this)
        historyContainer.removeAllViews()
        if (storage.history.isEmpty()) {
            val emptyTv = TextView(this).apply {
                text = "No translation history yet."
                setTextColor(palette.textSecondary)
                gravity = Gravity.CENTER
                setPadding(16, 48, 16, 16)
            }
            historyContainer.addView(emptyTv)
            return
        }

        val pad = (12 * resources.displayMetrics.density).toInt()
        val margin = (8 * resources.displayMetrics.density).toInt()

        for (item in storage.history) {
            val card = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                background = ThemeManager.cardDrawable(this@MainActivity, palette)
                setPadding(pad, pad, pad, pad)
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = margin }
            }

            val srcTv = TextView(this).apply {
                text = item.sourceText
                setTextColor(palette.textSecondary)
                textSize = 12.5f
            }

            val tgtTv = TextView(this).apply {
                text = item.translatedText
                setTextColor(palette.textPrimary)
                textSize = 14f
                textDirection = View.TEXT_DIRECTION_RTL
                gravity = Gravity.END
                setPadding(0, 6, 0, 8)
            }

            val copyItemBtn = Button(this).apply {
                text = "Copy"
                isAllCaps = false
                setTextColor(palette.textPrimary)
                backgroundTintList = ColorStateList.valueOf(palette.btnSecondary)
                setOnClickListener {
                    copyToClipboard(item.translatedText)
                    Toast.makeText(context, "Copied!", Toast.LENGTH_SHORT).show()
                }
            }

            card.addView(srcTv)
            card.addView(tgtTv)
            card.addView(copyItemBtn)
            historyContainer.addView(card)
        }
    }

    private fun copyToClipboard(text: String) {
        val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
        cm.setPrimaryClip(ClipData.newPlainText("SyTra", text))
    }
}