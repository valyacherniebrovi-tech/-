
using Android.App;
using Android.OS;
using Android.Views;
using Android.Content.PM;
using Android.Media;
using Android.Widget;
using SkiaSharp.Views.Android;

namespace DachaGame;

[Activity(
    Label = "Дача",
    MainLauncher = true,
    Exported = true,
    ScreenOrientation = ScreenOrientation.Landscape,
    ConfigurationChanges =
        ConfigChanges.Orientation |
        ConfigChanges.ScreenSize |
        ConfigChanges.KeyboardHidden)]
public class MainActivity : Activity
{
    private GameView? gameView;
    private MediaPlayer? music;
    private GameEngine? engine;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        engine = new GameEngine(this);

        gameView = new GameView(this, engine);

        SetContentView(gameView);

        engine.ProfileRequested += ShowProfile;
        engine.MusicRequested += StartMusic;

        engine.Start();
    }

    private void ShowProfile()
    {
        if (engine == null)
            return;

        var nick = new EditText(this)
        {
            Text = engine.Save.Nick,
            Hint = "Твой ник"
        };

        new AlertDialog.Builder(this)
            .SetTitle("Профиль дачника")
            .SetView(nick)
            .SetPositiveButton(
                "Сохранить",
                (_, _) =>
                {
                    if (engine == null)
                        return;

                    engine.Save.Nick =
                        string.IsNullOrWhiteSpace(nick.Text)
                        ? "Дачник"
                        : nick.Text.Trim();

                    engine.SaveNow();

                    gameView?.Invalidate();
                })
            .SetNeutralButton(
                "Повторить кат-сцену",
                (_, _) =>
                {
                    engine?.ReplayCutscene();
                    gameView?.Invalidate();
                })
            .SetNegativeButton(
                "Закрыть",
                (_, _) => { })
            .Show();
    }

    private void StartMusic()
    {
        if (music != null)
            return;

        MediaPlayer? player = null;

        try
        {
            var assetManager = Assets;

            using var afd = assetManager.OpenFd(
                "Sunny Dacha Morning (1).mp3");

            player = new MediaPlayer();

            player.SetDataSource(
                afd.FileDescriptor,
                afd.StartOffset,
                afd.Length);

            player.Looping = true;
            player.SetVolume(0.65f, 0.65f);

            player.Prepared += (_, _) =>
            {
                try
                {
                    player.Start();
                }
                catch
                {
                    // Музыка не должна останавливать игру.
                }
            };

            music = player;

            player.PrepareAsync();
        }
        catch
        {
            player?.Release();
            music = null;
        }
    }

    protected override void OnPause()
    {
        base.OnPause();

        try
        {
            music?.Pause();
        }
        catch
        {
        }

        engine?.SaveNow();
    }

    protected override void OnResume()
    {
        base.OnResume();

        if (engine?.MusicStarted == true &&
            music != null)
        {
            try
            {
                music.Start();
            }
            catch
            {
            }
        }

        gameView?.Invalidate();
    }

    protected override void OnDestroy()
    {
        engine?.SaveNow();

        try
        {
            music?.Stop();
            music?.Release();
        }
        catch
        {
        }

        music = null;

        base.OnDestroy();
    }
}
