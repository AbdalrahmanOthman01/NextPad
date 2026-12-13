package com.nextpad.client.export

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.graphics.Rect
import android.graphics.RectF
import android.graphics.pdf.PdfDocument
import android.os.Environment
import com.nextpad.client.model.DrawTool
import com.nextpad.client.model.DrawingStroke
import java.io.File
import java.io.FileOutputStream
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.sin

object WhiteboardExporter {

    fun exportPageToPng(
        context: Context,
        strokes: List<DrawingStroke>,
        width: Int = 1920,
        height: Int = 1080
    ): File {
        val dir = context.getExternalFilesDir(Environment.DIRECTORY_DOCUMENTS) ?: context.filesDir
        dir.mkdirs()
        val file = File(dir, "NextPad_Whiteboard_${System.currentTimeMillis()}.png")

        val bmp = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bmp)
        canvas.drawColor(Color.WHITE)
        renderStrokes(canvas, strokes, width.toFloat(), height.toFloat(), opaqueWhiteBackground = true)
        FileOutputStream(file).use { out ->
            bmp.compress(Bitmap.CompressFormat.PNG, 100, out)
        }
        bmp.recycle()
        return file
    }

    fun exportAnnotatedDisplayToPng(
        context: Context,
        backgroundFrame: Bitmap?,
        strokes: List<DrawingStroke>
    ): File {
        val dir = context.getExternalFilesDir(Environment.DIRECTORY_DOCUMENTS) ?: context.filesDir
        dir.mkdirs()
        val file = File(dir, "NextPad_Annotated_${System.currentTimeMillis()}.png")

        val w = backgroundFrame?.width ?: 1920
        val h = backgroundFrame?.height ?: 1080
        val bmp = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bmp)
        if (backgroundFrame != null) {
            canvas.drawBitmap(backgroundFrame, null, Rect(0, 0, w, h), null)
        } else {
            canvas.drawColor(Color.BLACK)
        }
        renderStrokes(canvas, strokes, w.toFloat(), h.toFloat(), opaqueWhiteBackground = false)
        FileOutputStream(file).use { out ->
            bmp.compress(Bitmap.CompressFormat.PNG, 100, out)
        }
        bmp.recycle()
        return file
    }

    fun exportPagesToPdf(
        context: Context,
        pages: List<List<DrawingStroke>>,
        width: Int = 1920,
        height: Int = 1080
    ): File {
        val dir = context.getExternalFilesDir(Environment.DIRECTORY_DOCUMENTS) ?: context.filesDir
        dir.mkdirs()
        val file = File(dir, "NextPad_Notes_${System.currentTimeMillis()}.pdf")

        val pdf = PdfDocument()
        pages.forEachIndexed { idx, strokes ->
            val pageInfo = PdfDocument.PageInfo.Builder(width, height, idx + 1).create()
            val page = pdf.startPage(pageInfo)
            page.canvas.drawColor(Color.WHITE)
            renderStrokes(page.canvas, strokes, width.toFloat(), height.toFloat(), opaqueWhiteBackground = true)
            pdf.finishPage(page)
        }
        FileOutputStream(file).use { out -> pdf.writeTo(out) }
        pdf.close()
        return file
    }

    private fun renderStrokes(
        canvas: Canvas,
        strokes: List<DrawingStroke>,
        w: Float,
        h: Float,
        opaqueWhiteBackground: Boolean
    ) {
        val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            style = Paint.Style.STROKE
            strokeCap = Paint.Cap.ROUND
            strokeJoin = Paint.Join.ROUND
        }

        strokes.forEach { stroke ->
            if (stroke.points.isEmpty() || stroke.tool == DrawTool.LASER) return@forEach
            if (stroke.tool == DrawTool.ERASER && !opaqueWhiteBackground) return@forEach

            paint.color = if (stroke.tool == DrawTool.ERASER) Color.WHITE else stroke.colorArgb.toInt()
            paint.alpha = if (stroke.tool == DrawTool.HIGHLIGHTER) 110 else 255
            paint.strokeWidth = stroke.strokeWidth * (if (stroke.tool == DrawTool.HIGHLIGHTER) 3f else 1f)

            val first = stroke.points.first()
            val last = stroke.points.last()
            when (stroke.tool) {
                DrawTool.LINE -> canvas.drawLine(first.x * w, first.y * h, last.x * w, last.y * h, paint)
                DrawTool.ARROW -> {
                    val x1 = first.x * w
                    val y1 = first.y * h
                    val x2 = last.x * w
                    val y2 = last.y * h
                    canvas.drawLine(x1, y1, x2, y2, paint)
                    val angle = atan2((y2 - y1).toDouble(), (x2 - x1).toDouble())
                    val headLen = 28.0
                    canvas.drawLine(x2, y2, (x2 - headLen * cos(angle - Math.PI / 6)).toFloat(), (y2 - headLen * sin(angle - Math.PI / 6)).toFloat(), paint)
                    canvas.drawLine(x2, y2, (x2 - headLen * cos(angle + Math.PI / 6)).toFloat(), (y2 - headLen * sin(angle + Math.PI / 6)).toFloat(), paint)
                }
                DrawTool.RECTANGLE -> canvas.drawRect(
                    minOf(first.x, last.x) * w,
                    minOf(first.y, last.y) * h,
                    maxOf(first.x, last.x) * w,
                    maxOf(first.y, last.y) * h,
                    paint
                )
                DrawTool.ELLIPSE -> canvas.drawOval(
                    RectF(
                        minOf(first.x, last.x) * w,
                        minOf(first.y, last.y) * h,
                        maxOf(first.x, last.x) * w,
                        maxOf(first.y, last.y) * h
                    ),
                    paint
                )
                else -> {
                    val path = Path()
                    path.moveTo(first.x * w, first.y * h)
                    stroke.points.drop(1).forEach { pt -> path.lineTo(pt.x * w, pt.y * h) }
                    canvas.drawPath(path, paint)
                }
            }
        }
    }
}
