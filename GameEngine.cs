
using Android.Content;
using System.Text.Json;

namespace DachaGame;

public enum GameState
{
    Splash,
    Loading,
    Cutscene,
    Playing
}

public sealed class GameSave
{
    public string Nick { get; set; } = "Дачник";
    public int Coins { get; set; } = 30;
    public float Energy { get; set; } = 100;
    public int BathJunk { get; set; }
    public bool CutsceneSeen { get; set; }

    public bool[] Planted { get; set; } = new bool[6];
    public bool[] Watered { get; set; } = new bool[6];
    public float[] Growth { get; set; } = new float[6];
}

public sealed class GameEngine
{
    private readonly string savePath;
    private DateTime lastUpdate = DateTime.UtcNow;
    private float sceneTime;

    public GameSave Save { get; private set; }
    public GameState State { get; private set; } = GameState.Splash;

    public float Loading { get; private set; }
    public float Zoom { get; private set; } = 1f;
    public float CameraX { get; private set; }
    public float CameraY { get; private set; }

    public bool MusicStarted { get; private set; }
    public string Message { get; private set; } = "";
    public float MessageTime { get; private set; }

    public event Action? ProfileRequested;
    public event Action? MusicRequested;

    public GameEngine(Context context)
    {
        savePath = Path.Combine(
            context.FilesDir!.AbsolutePath,
            "dacha-save.json");

        Save = LoadSave();
    }

    private GameSave LoadSave()
    {
        try
        {
            if (File.Exists(savePath))
            {
                var loaded = JsonSerializer.Deserialize<GameSave>(
                    File.ReadAllText(savePath));

                if (loaded != null)
                {
                    loaded.Planted = FixArray(loaded.Planted);
                    loaded.Watered = FixArray(loaded.Watered);
                    loaded.Growth = FixArray(loaded.Growth);
                    return loaded;
                }
            }
        }
        catch { }

        return new GameSave();
    }

    private static bool[] FixArray(bool[]? source)
    {
        var result = new bool[6];
        if (source != null)
            Array.Copy(source, result, Math.Min(source.Length, 6));
        return result;
    }

    private static float[] FixArray(float[]? source)
    {
        var result = new float[6];
        if (source != null)
            Array.Copy(source, result, Math.Min(source.Length, 6));
        return result;
    }

    public void SaveNow()
    {
        try
        {
            File.WriteAllText(
                savePath,
                JsonSerializer.Serialize(Save));
        }
        catch { }
    }

    public void Start()
    {
        State = GameState.Splash;
        sceneTime = 0;
        lastUpdate = DateTime.UtcNow;
    }

    public void Update()
    {
        var now = DateTime.UtcNow;
        float dt = Math.Clamp(
            (float)(now - lastUpdate).TotalSeconds, 0, 0.05f);

        lastUpdate = now;
        sceneTime += dt;

        if (MessageTime > 0)
            MessageTime -= dt;

        if (State == GameState.Splash && sceneTime >= 2.5f)
        {
            State = GameState.Loading;
            sceneTime = 0;
        }

        if (State == GameState.Loading)
        {
            Loading = Math.Min(1, Loading + dt * 0.35f);

            if (Loading >= 1)
            {
                if (!MusicStarted)
                {
                    MusicStarted = true;
                    MusicRequested?.Invoke();
                }

                State = Save.CutsceneSeen
                    ? GameState.Playing
                    : GameState.Cutscene;

                sceneTime = 0;
            }
        }

        if (State == GameState.Cutscene && sceneTime >= 18)
            FinishCutscene();

        bool changed = false;
        for (int i = 0; i < 6; i++)
        {
            if (Save.Watered[i] && Save.Growth[i] < 1)
            {
                Save.Growth[i] = Math.Min(1, Save.Growth[i] + dt / 90f);
                changed = true;
            }
        }

        if (changed && ((int)sceneTime % 5 == 0))
            SaveNow();
    }

    public void FinishCutscene()
    {
        Save.CutsceneSeen = true;
        SaveNow();
        State = GameState.Playing;
        sceneTime = 0;
    }

    public void ReplayCutscene()
    {
        State = GameState.Cutscene;
        sceneTime = 0;
        Save.CutsceneSeen = false;
        SaveNow();
    }

    public void SetZoom(float factor)
    {
        Zoom = Math.Clamp(Zoom * factor, 1f, 2.5f);
        CameraX = Math.Clamp(CameraX, -500, 500);
        CameraY = Math.Clamp(CameraY, -500, 500);
    }

    public void MoveCamera(float dx, float dy)
    {
        CameraX = Math.Clamp(CameraX + dx, -700, 700);
        CameraY = Math.Clamp(CameraY + dy, -700, 700);
    }

    public void ShowMessage(string value)
    {
        Message = value;
        MessageTime = 3;
    }

    public void Tap(float x, float y, float width, float height)
    {
        if (State == GameState.Cutscene)
        {
            if (x > width * 0.78f && y > height * 0.75f)
                FinishCutscene();
            else
                sceneTime += 3;
            return;
        }

        if (State != GameState.Playing) return;

        if (x < width * 0.16f && y < height * 0.16f)
        {
            ProfileRequested?.Invoke();
            return;
        }

        float nx = x / width;
        float ny = y / height;

        if (Inside(nx, ny, .532f, .185f, .578f, .268f))
        {
            if (Save.BathJunk < 3 && Save.Energy >= 5)
            {
                Save.BathJunk++;
                Save.Energy -= 5;
                ShowMessage($"Хлам убран: {Save.BathJunk}/3");
            }
            else
                ShowMessage("Здесь больше нечего убирать!");
        }
        else if (Inside(nx, ny, .355f, .335f, .392f, .425f))
        {
            Save.Energy = Math.Min(100, Save.Energy + 20);
            ShowMessage("Ты отдохнул: +20 энергии");
        }
        else if (Inside(nx, ny, .70f, .29f, .90f, .49f))
        {
            int col = nx > .80f ? 1 : 0;
            int row = Math.Clamp((int)((ny - .29f) / .20f * 3), 0, 2);
            int bed = row * 2 + col;

            if (!Save.Planted[bed])
            {
                if (Save.Coins < 2)
                {
                    ShowMessage("Нужно 2 монеты на семена");
                    return;
                }

                Save.Coins -= 2;
                Save.Planted[bed] = true;
                Save.Watered[bed] = false;
                Save.Growth[bed] = 0;
                ShowMessage("Семена посажены!");
            }
            else if (!Save.Watered[bed])
            {
                if (Save.Energy < 3)
                {
                    ShowMessage("Недостаточно энергии");
                    return;
                }

                Save.Energy -= 3;
                Save.Watered[bed] = true;
                ShowMessage("Грядка полита!");
            }
            else if (Save.Growth[bed] >= 1)
            {
                Save.Planted[bed] = false;
                Save.Watered[bed] = false;
                Save.Growth[bed] = 0;
                Save.Coins += 8;
                ShowMessage("Урожай собран: +8 монет!");
            }
            else
                ShowMessage("Растение ещё растёт!");
        }
        else if (nx > .90f && ny < .50f)
        {
            Save.Coins += 5;
            ShowMessage("Сосед подарил 5 монет!");
        }
        else
        {
            ShowMessage("Осмотрись вокруг!");
        }

        SaveNow();
    }

    private static bool Inside(
        float x, float y,
        float left, float top,
        float right, float bottom)
    {
        return x >= left && x <= right &&
               y >= top && y <= bottom;
    }
}
