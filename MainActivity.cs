
using Android.App;
using Android.OS;
using Android.Content.PM;
using Android.Media;
using Android.Views;
using Android.Widget;

namespace DachaGame;

[Activity(
    Label = "Дача",
    MainLauncher = true,
    Exported = true,
    ScreenOrientation = ScreenOrientation.Landscape,
    ConfigurationChanges = ConfigChanges.Orientation |
                           ConfigChanges.ScreenSize |
                           ConfigChanges.KeyboardHidden)]
public class MainActivity : Activity
{
    private GameEngine? engine;
    private GameView? gameView;
    private MediaPlayer? music;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        Window?.SetFlags(
            WindowManagerFlags.Fullscreen,
            WindowManagerFlags.Fullscreen);

        engine = new GameEngine(this);
        gameView = new GameView(this, engine);

        engine.ProfileRequested += ShowProfile;
        engine.MusicRequested += StartMusic;

        SetContentView(gameView);
        engine.Start();
    }

    private void ShowProfile()
    {
        if (engine == null) return;

        var nick = new EditText(this)
        {
            Text = engine.Save.Nick,
            Hint = "Твой ник"
        };

        new AlertDialog.Builder(this)
            .SetTitle("Профиль дачника")
            .SetView(nick)
            .SetPositiveButton("Сохранить", (_, _) =>
            {
                engine.Save.Nick =
                    string.IsNullOrWhiteSpace(nick.Text)
                    ? "Дачник"
                    : nick.Text.Trim();

                engine.SaveNow();
                gameView?.Invalidate();
            })
            .SetNeutralButton("Повторить историю", (_, _) =>
            {
                engine.ReplayCutscene();
            })
            .SetNegativeButton("Закрыть", (_, _) => { })
            .Show();
    }

    private void StartMusic()
    {
        if (music != null) return;

        try
        {
            var afd = Assets?.OpenFd("Sunny Dacha Morning (1).mp3");
            if (afd == null) return;

            music = new MediaPlayer();
            music.SetDataSource(
                afd.FileDescriptor,
                afd.StartOffset,
                afd.Length);
            afd.Close();

            music.Looping = true;
            music.SetVolume(0.65f, 0.65f);
            music.Prepared += (_, _) => music?.Start();
            music.PrepareAsync();
        }
        catch
        {
            music?.Release();
            music = null;
        }
    }

    protected override void OnPause()
    {
        base.OnPause();
        music?.Pause();
        engine?.SaveNow();
    }

    protected override void OnResume()
    {
        base.OnResume();

        if (engine?.MusicStarted == true && music != null)
            music.Start();

        gameView?.Invalidate();
    }

    protected override void OnDestroy()
    {
        engine?.SaveNow();
        music?.Release();
        music = null;
        base.OnDestroy();
    }
}
