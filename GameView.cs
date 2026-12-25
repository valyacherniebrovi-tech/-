
using Android.Content;
using Android.Views;
using SkiaSharp;
using SkiaSharp.Views.Android;

namespace DachaGame;

public sealed class GameView : SKCanvasView
{
    private readonly GameEngine engine;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly SKPaint text = new()
    {
        IsAntialias = true,
        Color = SKColors.White,
        Typeface = SKTypeface.FromFamilyName(
            "sans-serif", SKFontStyle.Bold)
    };

    private SKBitmap? map;
    private SKBitmap? logo;
    private SKBitmap? loading;

    private float downX, downY, lastX, lastY;
    private bool dragging;

    private readonly ScaleGestureDetector scaleDetector;

    public GameView(Context context, GameEngine game) : base(context)
    {
        engine = game;

        scaleDetector = new ScaleGestureDetector(
            context, new ZoomListener(engine));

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
            return stream == null ? null : SKBitmap.Decode(stream);
        }
        catch
        {
            return null;
        }
    }

    private void DrawGame(object? sender, SKPaintSurfaceEventArgs e)
    {
        engine.Update();

        var canvas = e.Surface.Canvas;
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

    private void DrawSplash(SKCanvas c, float w, float h)
    {
        c.Clear(new SKColor(250, 248, 239));

        float pulse = (float)(
            0.5 + 0.5 * Math.Sin(
                DateTime.UtcNow.Millisecond / 1000.0 *
                Math.PI * 2));

        if (logo != null)
        {
            paint.Color = SKColors.White.WithAlpha(
                (byte)(150 + pulse * 105));

            DrawContain(
                c, logo,
                w * .27f, h * .22f,
                w * .73f, h * .76f);
        }
        else
        {
            text.Color = new SKColor(105, 75, 43);
            text.TextSize = 48;
            c.DrawText("ДАЧА", w * .40f, h * .52f, text);
        }

        text.Color = new SKColor(130, 110, 80);
        text.TextSize = 18;
        c.DrawText("StoroCompany", w * .42f, h * .88f, text);

        paint.Color = SKColors.White;
        text.Color = SKColors.White;
    }

    private void DrawLoading(SKCanvas c, float w, float h)
    {
        if (loading != null)
            DrawCover(c, loading, w, h);
        else
            c.Clear(new SKColor(239, 226, 195));

        float barW = w * .48f;
        float barH = 24;
        float x = (w - barW) / 2;
        float y = h * .82f;

        paint.Color = new SKColor(75, 48, 28);
        c.DrawRoundRect(
            new SKRect(x - 5, y - 5, x + barW + 5, y + barH + 5),
            12, 12, paint);

        paint.Color = new SKColor(222, 181, 104);
        c.DrawRoundRect(
            new SKRect(x, y, x + barW, y + barH),
            9, 9, paint);

        paint.Color = new SKColor(137, 83, 37);
        c.DrawRoundRect(
            new SKRect(x, y, x + barW * engine.Loading, y + barH),
            9, 9, paint);

        text.Color = new SKColors();
        text.Color = new SKColor(75, 48, 28);
        text.TextSize = 22;

        string percent = $"{(int)(engine.Loading * 100)}%";
        c.DrawText(percent, w / 2 - 25, y + 58, text);

        paint.Color = SKColors.White;
        text.Color = SKColors.White;
    }

    private void DrawCutscene(SKCanvas c, float w, float h)
    {
        if (loading != null)
            DrawCover(c, loading, w, h);
        else
            c.Clear(new SKColor(183, 197, 151));

        paint.Color = new SKColor(32, 27, 20, 220);
        c.DrawRect(0, h * .65f, w, h, paint);

        text.Color = SKColors.White;
        text.TextSize = 29;
        c.DrawText(
            "Добро пожаловать на дачу!",
            w * .07f, h * .75f, text);

        text.TextSize = 20;
        c.DrawText(
            "Наша семья начинает новую жизнь за городом.",
            w * .07f, h * .84f, text);

        paint.Color = new SKColor(125, 79, 35);
        c.DrawRoundRect(
            new SKRect(w * .81f, h * .79f, w * .96f, h * .93f),
            12, 12, paint);

        text.TextSize = 18;
        c.DrawText("Пропустить", w * .825f, h * .875f, text);

        paint.Color = SKColors.White;
    }

    private void DrawWorld(SKCanvas c, float w, float h)
    {
        c.Save();

        c.Translate(engine.CameraX, engine.CameraY);
        c.Scale(engine.Zoom);

        if (map != null)
            DrawCover(c, map, w, h);
        else
            c.Clear(new SKColor(139, 173, 105));

        c.Restore();

        paint.Color = new SKColor(35, 29, 21, 220);
        c.DrawRoundRect(
            new SKRect(12, 12, 265, 105),
            15, 15, paint);

        paint.Color = new SKColor(220, 176, 82);
        c.DrawCircle(48, 48, 25, paint);

        text.Color = new SKColor(45, 35, 20);
        text.TextSize = 20;
        c.DrawText("Д", 41, 55, text);

        text.Color = SKColors.White;
        text.TextSize = 18;
        c.DrawText(engine.Save.Nick, 85, 39, text);

        text.TextSize = 16;
        c.DrawText($"Монеты: {engine.Save.Coins}", 85, 65, text);
        c.DrawText($"Энергия: {(int)engine.Save.Energy}", 85, 88, text);

        paint.Color = SKColors.White;

        DrawActionHint(c, w, h);
    }

    private void DrawActionHint(SKCanvas c, float w, float h)
    {
        paint.Color = new SKColor(30, 25, 18, 175);
        c.DrawRoundRect(
            new SKRect(w * .30f, h * .91f, w * .70f, h * .98f),
            12, 12, paint);

        text.Color = SKColors.White;
        text.TextSize = 15;

        c.DrawText(
            "Нажимай на объекты дачи",
            w * .36f, h * .955f, text);

        paint.Color = SKColors.White;
    }

    private void DrawMessage(SKCanvas c, float w, float h)
    {
        paint.Color = new SKColor(35, 29, 21, 225);

        c.DrawRoundRect(
            new SKRect(w * .18f, h * .10f, w * .82f, h * .23f),
            14, 14, paint);

        text.Color = SKColors.White;
        text.TextSize = 20;

        c.DrawText(
            engine.Message,
            w * .22f, h * .18f, text);

        paint.Color = SKColors.White;
    }

    private void DrawCover(
        SKCanvas c, SKBitmap bitmap, float w, float h)
    {
        float scale = Math.Max(
            w / bitmap.Width,
            h / bitmap.Height);

        float dw = bitmap.Width * scale;
        float dh = bitmap.Height * scale;

        var dst = new SKRect(
            (w - dw) / 2,
            (h - dh) / 2,
            (w + dw) / 2,
            (h + dh) / 2);

        c.DrawBitmap(bitmap, dst, paint);
    }

    private void DrawContain(
        SKCanvas c, SKBitmap bitmap,
        float left, float top, float right, float bottom)
    {
        float areaW = right - left;
        float areaH = bottom - top;

        float scale = Math.Min(
            areaW / bitmap.Width,
            areaH / bitmap.Height);

        float dw = bitmap.Width * scale;
        float dh = bitmap.Height * scale;

        var dst = new SKRect(
            left + (areaW - dw) / 2,
            top + (areaH - dh) / 2,
            left + (areaW + dw) / 2,
            top + (areaH + dh) / 2);

        c.DrawBitmap(bitmap, dst, paint);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null) return false;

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
                        e.GetX(), e.GetY(), Width, Height);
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
