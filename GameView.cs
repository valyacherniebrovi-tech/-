
using Android.Content;
using Android.Views;
using SkiaSharp;
using SkiaSharp.Views.Android;

namespace DachaGame;

public class GameView : SKCanvasView
{
    private readonly GameEngine engine;

    private readonly SKPaint paint = new()
    {
        IsAntialias = true
    };

    private readonly SKPaint textPaint = new()
    {
        IsAntialias = true,
        Color = SKColors.White
    };

    private readonly SKFont textFont = new(
        SKTypeface.FromFamilyName(
            "sans-serif",
            SKFontStyle.Bold),
        23);

    private SKBitmap? map;
    private SKBitmap? logo;
    private SKBitmap? loading;

    private float downX;
    private float downY;
    private float lastX;
    private float lastY;
    private bool dragging;

    private readonly ScaleGestureDetector scaleDetector;

    public GameView(Context context, GameEngine game)
        : base(context)
    {
        engine = game;

        scaleDetector = new ScaleGestureDetector(
            context,
            new ZoomListener(engine));

        LoadImage("map.png", b => map = b);
        LoadImage("logo.png", b => logo = b);
        LoadImage("loading.png", b => loading = b);

        PaintSurface += DrawGame;
    }

    private void LoadImage(
        string name,
        Action<SKBitmap> callback)
    {
        try
        {
            using var stream = Context.Assets?.Open(name);

            if (stream == null)
                return;

            var bitmap = SKBitmap.Decode(stream);

            if (bitmap != null)
                callback(bitmap);
        }
        catch
        {
            // Отсутствующая картинка не должна
            // останавливать игру.
        }
    }

    private void DrawGame(
        object? sender,
        SKPaintSurfaceEventArgs e)
    {
        engine.Update();

        SKCanvas canvas = e.Surface.Canvas;

        float w = e.Info.Width;
        float h = e.Info.Height;

        canvas.Clear(new SKColor(247, 241, 220));

        switch (engine.State)
        {
            case GameState.Splash:
                DrawSplash(canvas, w, h);
                break;

            case GameState.Loading:
                DrawLoading(canvas, w, h);
                break;

            case GameState.Cutscene:
                DrawCutscene(canvas, w, h);
                break;

            case GameState.Playing:
                DrawWorld(canvas, w, h);
                break;
        }

        if (engine.MessageTime > 0)
            DrawMessage(canvas, w, h);

        PostInvalidateDelayed(16);
    }

    private void DrawText(
        SKCanvas canvas,
        string value,
        float x,
        float y,
        float size)
    {
        textFont.Size = size;

        canvas.DrawText(
            value,
            x,
            y,
            SKTextAlign.Left,
            textFont,
            textPaint);
    }

    private void DrawSplash(
        SKCanvas canvas,
        float w,
        float h)
    {
        canvas.Clear(new SKColor(250, 248, 239));

        if (logo != null)
        {
            paint.Color = SKColors.White;

            canvas.DrawBitmap(
                logo,
                new SKRect(
                    w * 0.25f,
                    h * 0.30f,
                    w * 0.75f,
                    h * 0.70f),
                paint);
        }

        textPaint.Color = new SKColor(130, 110, 80);

        DrawText(
            canvas,
            "StoroCompany",
            w / 2 - 75,
            h * 0.80f,
            20);

        textPaint.Color = SKColors.White;
    }

    private void DrawLoading(
        SKCanvas canvas,
        float w,
        float h)
    {
        DrawCover(canvas, loading, w, h);

        float barW = w * 0.48f;
        float barH = 25;

        float x = (w - barW) / 2;
        float y = h * 0.83f;

        paint.Color = new SKColor(85, 49, 25);

        canvas.DrawRoundRect(
            new SKRect(
                x - 5,
                y - 5,
                x + barW + 5,
                y + barH + 5),
            12,
            12,
            paint);

        paint.Color = new SKColor(221, 177, 91);

        canvas.DrawRoundRect(
            new SKRect(x, y, x + barW, y + barH),
            9,
            9,
            paint);

        paint.Color = new SKColor(137, 83, 37);

        canvas.DrawRoundRect(
            new SKRect(
                x,
                y,
                x + barW * engine.Loading,
                y + barH),
            9,
            9,
            paint);

        DrawText(
            canvas,
            $"{(int)(engine.Loading * 100)}%",
            w / 2 - 24,
            y + 55,
            23);

        paint.Color = SKColors.White;
    }

    private void DrawCutscene(
        SKCanvas canvas,
        float w,
        float h)
    {
        DrawCover(canvas, loading, w, h);

        paint.Color = new SKColor(30, 25, 17, 205);

        canvas.DrawRect(
            0,
            h * 0.67f,
            w,
            h,
            paint);

        DrawText(
            canvas,
            "Добро пожаловать на дачу!",
            w * 0.08f,
            h * 0.77f,
            26);

        DrawText(
            canvas,
            "Наша семья начинает новую жизнь за городом.",
            w * 0.08f,
            h * 0.85f,
            19);

        paint.Color = new SKColor(125, 79, 35);

        canvas.DrawRoundRect(
            new SKRect(
                w * 0.82f,
                h * 0.79f,
                w * 0.96f,
                h * 0.93f),
            12,
            12,
            paint);

        DrawText(
            canvas,
            "Пропустить",
            w * 0.835f,
            h * 0.875f,
            18);

        paint.Color = SKColors.White;
    }

    private void DrawWorld(
        SKCanvas canvas,
        float w,
        float h)
    {
        canvas.Save();

        canvas.Translate(
            engine.CameraX,
            engine.CameraY);

        canvas.Scale(engine.Zoom);

        DrawCover(canvas, map, w, h);

        canvas.Restore();

        paint.Color = new SKColor(35, 29, 21, 210);

        canvas.DrawRoundRect(
            new SKRect(12, 12, 245, 90),
            17,
            17,
            paint);

        paint.Color = new SKColor(220, 176, 82);

        canvas.DrawCircle(48, 48, 26, paint);

        DrawText(
            canvas,
            engine.Save.Nick,
            85,
            42,
            19);

        DrawText(
            canvas,
            $"Монеты: {engine.Save.Coins}",
            85,
            69,
            17);

        DrawText(
            canvas,
            $"Силы: {(int)engine.Save.Energy}",
            85,
            87,
            17);

        paint.Color = SKColors.White;
    }

    private void DrawMessage(
        SKCanvas canvas,
        float w,
        float h)
    {
        paint.Color = new SKColor(35, 29, 21, 225);

        canvas.DrawRoundRect(
            new SKRect(
                w * 0.18f,
                h * 0.10f,
                w * 0.82f,
                h * 0.23f),
            14,
            14,
            paint);

        DrawText(
            canvas,
            engine.Message,
            w * 0.22f,
            h * 0.18f,
            20);

        paint.Color = SKColors.White;
    }

    private void DrawCover(
        SKCanvas canvas,
        SKBitmap? bitmap,
        float w,
        float h)
    {
        if (bitmap == null)
            return;

        float scale = Math.Max(
            w / bitmap.Width,
            h / bitmap.Height);

        float dw = bitmap.Width * scale;
        float dh = bitmap.Height * scale;

        var destination = new SKRect(
            (w - dw) / 2,
            (h - dh) / 2,
            (w + dw) / 2,
            (h + dh) / 2);

        canvas.DrawBitmap(
            bitmap,
            destination,
            paint);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null)
            return false;

        scaleDetector.OnTouchEvent(e);

        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:

                downX = e.GetX();
                downY = e.GetY();

                lastX = downX;
                lastY = downY;

                dragging = true;

                return true;

            case MotionEventActions.PointerDown:

                dragging = false;

                return true;

            case MotionEventActions.Move:

                if (dragging &&
                    !scaleDetector.IsInProgress &&
                    engine.State == GameState.Playing &&
                    engine.Zoom > 1f)
                {
                    engine.MoveCamera(
                        e.GetX() - lastX,
                        e.GetY() - lastY);
                }

                lastX = e.GetX();
                lastY = e.GetY();

                Invalidate();

                return true;

            case MotionEventActions.Up:

                if (dragging &&
                    Math.Abs(e.GetX() - downX) < 12 &&
                    Math.Abs(e.GetY() - downY) < 12)
                {
                    engine.Tap(
                        e.GetX(),
                        e.GetY(),
                        Width,
                        Height);
                }

                dragging = false;

                Invalidate();

                return true;

            case MotionEventActions.Cancel:

                dragging = false;

                return true;
        }

        return true;
    }

    private sealed class ZoomListener
        : ScaleGestureDetector.SimpleOnScaleGestureListener
    {
        private readonly GameEngine engine;

        public ZoomListener(GameEngine game)
        {
            engine = game;
        }

        public override bool OnScale(
            ScaleGestureDetector detector)
        {
            engine.SetZoom(detector.ScaleFactor);

            return true;
        }
    }
}
