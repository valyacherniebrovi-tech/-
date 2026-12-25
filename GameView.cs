
using Android.Content;
using Android.Views;
using SkiaSharp;
using SkiaSharp.Views.Android;

namespace DachaGame;

public sealed class GameView : SKCanvasView
{
    private readonly GameEngine engine;

    private readonly SKPaint paint = new()
    {
        IsAntialias = true
    };

    private readonly SKPaint text = new()
    {
        IsAntialias = true,
        Color = SKColors.White,
        Typeface = SKTypeface.FromFamilyName(
            "sans-serif",
            SKFontStyle.Bold)
    };

    private SKBitmap? map;
    private SKBitmap? logo;
    private SKBitmap? loading;

    private float downX;
    private float downY;
    private float lastX;
    private float lastY;
    private bool dragging;

    private readonly ScaleGestureDetector scaleDetector;

    public GameView(Context context, GameEngine game) : base(context)
    {
        engine = game;

        scaleDetector = new ScaleGestureDetector(
            context,
            new ZoomListener(engine));

        map = LoadImage(
            "file_00000000aa28920a88a07797de2793f4.png");

        logo = LoadImage(
            "file_00000000c278920aa871639f902c3988.png");

        loading = LoadImage(
            "file_00000000f4bc921091a8d4a65dc80ced.png");

        PaintSurface += DrawGame;
    }

    private SKBitmap? LoadImage(string filename)
    {
        try
        {
            using var stream = Context.Assets?.Open(filename);

            if (stream == null)
                return null;

            return SKBitmap.Decode(stream);
        }
        catch
        {
            return null;
        }
    }

    private void DrawGame(object? sender, SKPaintSurfaceEventArgs e)
    {
        engine.Update();

        SKCanvas canvas = e.Surface.Canvas;

        float width = e.Info.Width;
        float height = e.Info.Height;

        canvas.Clear(new SKColor(247, 241, 220));

        switch (engine.State)
        {
            case GameState.Splash:
                DrawSplash(canvas, width, height);
                break;

            case GameState.Loading:
                DrawLoading(canvas, width, height);
                break;

            case GameState.Cutscene:
                DrawCutscene(canvas, width, height);
                break;

            case GameState.Playing:
                DrawWorld(canvas, width, height);
                break;
        }

        if (engine.MessageTime > 0)
            DrawMessage(canvas, width, height);

        PostInvalidateDelayed(16);
    }

    private void DrawSplash(SKCanvas canvas, float width, float height)
    {
        canvas.Clear(new SKColor(250, 248, 239));

        if (logo != null)
        {
            DrawContain(
                canvas,
                logo,
                width * 0.25f,
                height * 0.20f,
                width * 0.75f,
                height * 0.76f);
        }
        else
        {
            text.Color = new SKColor(105, 75, 43);
            text.TextSize = 48;
            canvas.DrawText(
                "ДАЧА",
                width * 0.40f,
                height * 0.52f,
                text);
        }

        text.Color = new SKColor(130, 110, 80);
        text.TextSize = 18;

        canvas.DrawText(
            "StoroCompany",
            width * 0.42f,
            height * 0.88f,
            text);

        text.Color = SKColors.White;
    }

    private void DrawLoading(SKCanvas canvas, float width, float height)
    {
        if (loading != null)
            DrawCover(canvas, loading, width, height);
        else
            canvas.Clear(new SKColor(239, 226, 195));

        float barWidth = width * 0.48f;
        float barHeight = 24;
        float x = (width - barWidth) / 2;
        float y = height * 0.82f;

        paint.Color = new SKColor(75, 48, 28);

        canvas.DrawRoundRect(
            new SKRect(
                x - 5,
                y - 5,
                x + barWidth + 5,
                y + barHeight + 5),
            12,
            12,
            paint);

        paint.Color = new SKColor(222, 181, 104);

        canvas.DrawRoundRect(
            new SKRect(
                x,
                y,
                x + barWidth,
                y + barHeight),
            9,
            9,
            paint);

        paint.Color = new SKColor(137, 83, 37);

        canvas.DrawRoundRect(
            new SKRect(
                x,
                y,
                x + barWidth * engine.Loading,
                y + barHeight),
            9,
            9,
            paint);

        text.Color = new SKColor(75, 48, 28);
        text.TextSize = 22;

        string percent = $"{(int)(engine.Loading * 100)}%";

        canvas.DrawText(
            percent,
            width / 2 - 25,
            y + 58,
            text);

        paint.Color = SKColors.White;
        text.Color = SKColors.White;
    }

    private void DrawCutscene(SKCanvas canvas, float width, float height)
    {
        if (loading != null)
            DrawCover(canvas, loading, width, height);
        else
            canvas.Clear(new SKColor(183, 197, 151));

        paint.Color = new SKColor(32, 27, 20, 220);

        canvas.DrawRect(
            0,
            height * 0.65f,
            width,
            height,
            paint);

        text.Color = SKColors.White;
        text.TextSize = 29;

        canvas.DrawText(
            "Добро пожаловать на дачу!",
            width * 0.07f,
            height * 0.75f,
            text);

        text.TextSize = 20;

        canvas.DrawText(
            "Наша семья начинает новую жизнь за городом.",
            width * 0.07f,
            height * 0.84f,
            text);

        paint.Color = new SKColor(125, 79, 35);

        canvas.DrawRoundRect(
            new SKRect(
                width * 0.81f,
                height * 0.79f,
                width * 0.96f,
                height * 0.93f),
            12,
            12,
            paint);

        text.TextSize = 18;

        canvas.DrawText(
            "Пропустить",
            width * 0.825f,
            height * 0.875f,
            text);

        paint.Color = SKColors.White;
    }

    private void DrawWorld(SKCanvas canvas, float width, float height)
    {
        canvas.Save();

        canvas.Translate(engine.CameraX, engine.CameraY);
        canvas.Scale(engine.Zoom);

        if (map != null)
            DrawCover(canvas, map, width, height);
        else
            canvas.Clear(new SKColor(139, 173, 105));

        canvas.Restore();

        paint.Color = new SKColor(35, 29, 21, 220);

        canvas.DrawRoundRect(
            new SKRect(12, 12, 265, 105),
            15,
            15,
            paint);

        paint.Color = new SKColor(220, 176, 82);
        canvas.DrawCircle(48, 48, 25, paint);

        text.Color = new SKColor(45, 35, 20);
        text.TextSize = 20;

        canvas.DrawText("Д", 41, 55, text);

        text.Color = SKColors.White;
        text.TextSize = 18;

        canvas.DrawText(
            engine.Save.Nick,
            85,
            39,
            text);

        text.TextSize = 16;

        canvas.DrawText(
            $"Монеты: {engine.Save.Coins}",
            85,
            65,
            text);

        canvas.DrawText(
            $"Энергия: {(int)engine.Save.Energy}",
            85,
            88,
            text);

        DrawActionHint(canvas, width, height);

        paint.Color = SKColors.White;
    }

    private void DrawActionHint(SKCanvas canvas, float width, float height)
    {
        paint.Color = new SKColor(30, 25, 18, 175);

        canvas.DrawRoundRect(
            new SKRect(
                width * 0.30f,
                height * 0.91f,
                width * 0.70f,
                height * 0.98f),
            12,
            12,
            paint);

        text.Color = SKColors.White;
        text.TextSize = 15;

        canvas.DrawText(
            "Нажимай на объекты дачи",
            width * 0.36f,
            height * 0.955f,
            text);
    }

    private void DrawMessage(SKCanvas canvas, float width, float height)
    {
        paint.Color = new SKColor(35, 29, 21, 225);

        canvas.DrawRoundRect(
            new SKRect(
                width * 0.18f,
                height * 0.10f,
                width * 0.82f,
                height * 0.23f),
            14,
            14,
            paint);

        text.Color = SKColors.White;
        text.TextSize = 20;

        canvas.DrawText(
            engine.Message,
            width * 0.22f,
            height * 0.18f,
            text);
    }

    private void DrawCover(
        SKCanvas canvas,
        SKBitmap bitmap,
        float width,
        float height)
    {
        float scale = Math.Max(
            width / bitmap.Width,
            height / bitmap.Height);

        float drawWidth = bitmap.Width * scale;
        float drawHeight = bitmap.Height * scale;

        var destination = new SKRect(
            (width - drawWidth) / 2,
            (height - drawHeight) / 2,
            (width + drawWidth) / 2,
            (height + drawHeight) / 2);

        canvas.DrawBitmap(bitmap, destination, paint);
    }

    private void DrawContain(
        SKCanvas canvas,
        SKBitmap bitmap,
        float left,
        float top,
        float right,
        float bottom)
    {
        float areaWidth = right - left;
        float areaHeight = bottom - top;

        float scale = Math.Min(
            areaWidth / bitmap.Width,
            areaHeight / bitmap.Height);

        float drawWidth = bitmap.Width * scale;
        float drawHeight = bitmap.Height * scale;

        var destination = new SKRect(
            left + (areaWidth - drawWidth) / 2,
            top + (areaHeight - drawHeight) / 2,
            left + (areaWidth + drawWidth) / 2,
            top + (areaHeight + drawHeight) / 2);

        canvas.DrawBitmap(bitmap, destination, paint);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null)
            return false;

        scaleDetector.OnTouchEvent(e);

        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                downX = lastX = e.GetX();
                downY = lastY = e.GetY();
                dragging = true;
                return true;

            case MotionEventActions.PointerDown:
                dragging = false;
                return true;

            case MotionEventActions.Move:
                if (dragging &&
                    !scaleDetector.IsInProgress &&
                    engine.State == GameState.Playing &&
                    engine.Zoom > 1.01f)
                {
                    engine.MoveCamera(
                        e.GetX() - lastX,
                        e.GetY() - lastY);
                }

                lastX = e.GetX();
                lastY = e.GetY();

                InvalidateSurface();
                return true;

            case MotionEventActions.Up:
                if (dragging &&
                    Math.Abs(e.GetX() - downX) < 14 &&
                    Math.Abs(e.GetY() - downY) < 14)
                {
                    engine.Tap(
                        e.GetX(),
                        e.GetY(),
                        Width,
                        Height);
                }

                dragging = false;
                InvalidateSurface();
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

        public ZoomListener(GameEngine value)
        {
            engine = value;
        }

        public override bool OnScale(ScaleGestureDetector detector)
        {
            engine.SetZoom(detector.ScaleFactor);
            return true;
        }
    }
}
