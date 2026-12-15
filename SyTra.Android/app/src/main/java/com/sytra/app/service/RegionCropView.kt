package com.sytra.app.service

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.PorterDuff
import android.graphics.PorterDuffXfermode
import android.graphics.Rect
import android.graphics.RectF
import android.view.MotionEvent
import android.view.View
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min

class RegionCropView(
    context: Context,
    private val onRegionSelected: (Rect) -> Unit,
    private val onCancelled: () -> Unit
) : View(context) {

    private val dimPaint = Paint().apply {
        color = Color.argb(120, 0, 0, 0)
    }

    private val clearPaint = Paint().apply {
        xfermode = PorterDuffXfermode(PorterDuff.Mode.CLEAR)
    }

    private val borderPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#00A878")
        style = Paint.Style.STROKE
        strokeWidth = 5f
    }

    private val hintBgPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.argb(220, 13, 30, 34)
    }

    private val hintTextPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.WHITE
        textSize = 36f
        textAlign = Paint.Align.CENTER
    }

    private var startX = 0f
    private var startY = 0f
    private var curX = 0f
    private var curY = 0f

    private var rawStartX = 0f
    private var rawStartY = 0f
    private var rawCurX = 0f
    private var rawCurY = 0f

    private var isDragging = false

    init {
        setLayerType(LAYER_TYPE_SOFTWARE, null)
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        canvas.drawRect(0f, 0f, width.toFloat(), height.toFloat(), dimPaint)

        if (isDragging) {
            val rect = RectF(
                min(startX, curX),
                min(startY, curY),
                max(startX, curX),
                max(startY, curY)
            )
            canvas.drawRect(rect, clearPaint)
            canvas.drawRect(rect, borderPaint)
        } else {
            val boxW = width * 0.78f
            val left = (width - boxW) / 2f
            val top = height * 0.12f
            val pill = RectF(left, top, left + boxW, top + 96f)
            canvas.drawRoundRect(pill, 24f, 24f, hintBgPaint)
            canvas.drawText(
                "Drag over text (Tap to cancel)",
                width / 2f,
                top + 60f,
                hintTextPaint
            )
        }
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                startX = event.x
                startY = event.y
                curX = event.x
                curY = event.y

                rawStartX = event.rawX
                rawStartY = event.rawY
                rawCurX = event.rawX
                rawCurY = event.rawY

                isDragging = true
                invalidate()
                return true
            }

            MotionEvent.ACTION_MOVE -> {
                curX = event.x
                curY = event.y
                rawCurX = event.rawX
                rawCurY = event.rawY
                invalidate()
                return true
            }

            MotionEvent.ACTION_UP -> {
                isDragging = false
                val w = abs(rawCurX - rawStartX)
                val h = abs(rawCurY - rawStartY)
                if (w < 24f || h < 24f) {
                    onCancelled()
                } else {
                    val cropRect = Rect(
                        min(rawStartX, rawCurX).toInt(),
                        min(rawStartY, rawCurY).toInt(),
                        max(rawStartX, rawCurX).toInt(),
                        max(rawStartY, rawCurY).toInt()
                    )
                    onRegionSelected(cropRect)
                }
                return true
            }

            MotionEvent.ACTION_CANCEL -> {
                isDragging = false
                onCancelled()
                return true
            }
        }
        return super.onTouchEvent(event)
    }
}