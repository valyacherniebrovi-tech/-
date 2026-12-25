using System;
using System.Collections.Generic;
using System.IO;
using Android.Accounts;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Media;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using SkiaSharp;
using SkiaSharp.Views.Android;

namespace StoroCompany.Dacha
{
    public class GameCanvasView : SKCanvasView
    {
        private readonly MainActivity _activity;

        public GameCanvasView(MainActivity activity) : base(activity)
        {
            _activity = activity;
            Focusable = true;
            FocusableInTouchMode = true;
        }

        protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
        {
            base.OnPaintSurface(e);
            _activity?.Engine?.Render(e.Surface.Canvas, e.Info.Width, e.Info.Height, e.Info.Density);
        }

        public override bool OnTouchEvent(MotionEvent e)
        {
            bool handled = _activity != null && _activity.HandleCanvasTouch(e);
            return handled || base.OnTouchEvent(e);
        }
    }

    [Activity(
        Label = "Дача",
        MainLauncher = true,
        Icon = "@drawable/app_icon",
        Theme = "@android:style/Theme.NoTitleBar.Fullscreen",
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden,
        ScreenOrientation = ScreenOrientation.FullSensor)]
    public class MainActivity : Activity
    {
        private const int RequestChooseAccount = 1001;
        private const int RequestPickImage = 1002;

        private GameCanvasView _canvasView;
        private readonly Handler _handler = new Handler(Looper.MainLooper);
        private MediaPlayer _mediaPlayer;
        private ScaleGestureDetector _scaleDetector;

        private bool _isResumed;
        private bool _isPinching;
        private bool _isDragging;
        private bool _suppressNextUp;
        private float _downX, _downY, _lastTouchX, _lastTouchY;
        private float _touchSlop;
        private long _downTime;
        private long _lastFrameTimeMs;
        private Action _frameAction;

        private bool _musicRequested;
        private bool _musicStarted;

        public GameEngine Engine { get; private set; }

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            Window.AddFlags(WindowManagerFlags.KeepScreenOn);
            Window.SetFlags(WindowManagerFlags.Fullscreen, WindowManagerFlags.Fullscreen);

            _touchSlop = 14f * Resources.DisplayMetrics.Density;

            Engine = new GameEngine(Assets, FilesDir.AbsolutePath);
            Engine.OnStartMusic = () =>
            {
                _musicRequested = true;
                RunOnUiThread(StartMusicIfNeeded);
            };
            Engine.OnOpenProfile = () => RunOnUiThread(ShowProfileDialog);

            _canvasView = new GameCanvasView(this);
            SetContentView(_canvasView);

            _scaleDetector = new ScaleGestureDetector(this, new DachaScaleListener(this));
            _isResumed = true;
        }

        protected override void OnResume()
        {
            base.OnResume();
            _isResumed = true;
            StartFrameLoop();
            if (_musicRequested)
                StartMusicIfNeeded();
            else if (_mediaPlayer != null && _musicStarted && !_mediaPlayer.IsPlaying)
            {
                try { _mediaPlayer.Start(); } catch { }
            }
        }

        protected override void OnPause()
        {
            base.OnPause();
            _isResumed = false;
            _handler.RemoveCallbacksAndMessages(null);
            Engine?.OnPause();

            if (_mediaPlayer != null && _musicStarted)
            {
                try
                {
                    if (_mediaPlayer.IsPlaying)
                        _mediaPlayer.Pause();
                }
                catch { }
            }
        }

        protected override void OnDestroy()
        {
            _handler.RemoveCallbacksAndMessages(null);
            if (_mediaPlayer != null)
            {
                try
                {
                    if (_mediaPlayer.IsPlaying) _mediaPlayer.Stop();
                    _mediaPlayer.Release();
                }
                catch { }
                _mediaPlayer = null;
            }
            Engine?.Dispose();
            Engine = null;
            base.OnDestroy();
        }

        private void StartFrameLoop()
        {
            if (_frameAction == null)
            {
                _frameAction = () =>
                {
                    if (!_isResumed) return;
                    long now = SystemClock.UptimeMillis();
                    float dt = Math.Max(0.001f, Math.Min(0.05f, (now - _lastFrameTimeMs) / 1000f));
                    _lastFrameTimeMs = now;
                    Engine?.Update(dt);
                    _canvasView?.Invalidate();
                    _handler.PostDelayed(_frameAction, 16);
                };
            }
            _lastFrameTimeMs = SystemClock.UptimeMillis();
            _handler.RemoveCallbacksAndMessages(null);
            _handler.PostDelayed(_frameAction, 16);
        }

        private void StartMusicIfNeeded()
        {
            if (_musicStarted) return;
            try
            {
                var afd = Assets.OpenFd("music.mp3");
                _mediaPlayer = new MediaPlayer();
                _mediaPlayer.SetDataSource(afd.FileDescriptor, afd.StartOffset, afd.Length);
                _mediaPlayer.Looping = true;
                _mediaPlayer.Prepare();
                _mediaPlayer.Start();
                _musicStarted = true;
            }
            catch
            {
                // Если не удалось запустить через OpenFd, пробуем через FileStream/AssetDescriptor fallback
                try
                {
                    using var stream = Assets.Open("music.mp3");
                    var tempPath = Path.Combine(CacheDir.AbsolutePath, "bg_music.mp3");
                    using (var fs = File.Create(tempPath))
                    {
                        stream.CopyTo(fs);
                    }
                    _mediaPlayer = new MediaPlayer();
                    _mediaPlayer.SetDataSource(tempPath);
                    _mediaPlayer.Looping = true;
                    _mediaPlayer.Prepare();
                    _mediaPlayer.Start();
                    _musicStarted = true;
                }
                catch { }
            }
        }

        private class DachaScaleListener : Java.Lang.Object, ScaleGestureDetector.IOnScaleGestureListener
        {
            private readonly MainActivity _activity;
            public DachaScaleListener(MainActivity activity) => _activity = activity;

            public bool OnScale(ScaleGestureDetector detector)
            {
                _activity.HandlePinchZoom(detector.ScaleFactor, detector.FocusX, detector.FocusY);
                return true;
            }

            public bool OnScaleBegin(ScaleGestureDetector detector)
            {
                _activity.HandlePinchBegin();
                return true;
            }

            public void OnScaleEnd(ScaleGestureDetector detector)
            {
                _activity.HandlePinchEnd();
            }
        }

        public void HandlePinchBegin()
        {
            _isPinching = true;
            _isDragging = false;
            _suppressNextUp = true;
            Engine?.CancelInteractionDrag();
        }

        public void HandlePinchZoom(float scaleFactor, float focusX, float focusY)
        {
            _isPinching = true;
            _isDragging = false;
            _suppressNextUp = true;
            Engine?.OnPinchZoom(scaleFactor, focusX, focusY);
            _canvasView?.Invalidate();
        }

        public void HandlePinchEnd()
        {
            _isPinching = false;
            _isDragging = false;
            _suppressNextUp = true;
        }

        public bool HandleCanvasTouch(MotionEvent e)
        {
            if (_scaleDetector != null)
                _scaleDetector.OnTouchEvent(e);

            int pointerCount = e.PointerCount;

            if (pointerCount >= 2)
            {
                _isPinching = true;
                _isDragging = false;
                _suppressNextUp = true;
                Engine?.CancelInteractionDrag();
                return true;
            }

            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    _isPinching = false;
                    _isDragging = false;
                    _lastTouchX = e.GetX();
                    _lastTouchY = e.GetY();
                    _downX = _lastTouchX;
                    _downY = _lastTouchY;
                    _downTime = Java.Lang.JavaSystem.CurrentMillis();
                    return true;

                case MotionEventActions.PointerDown:
                    _isPinching = true;
                    _isDragging = false;
                    _suppressNextUp = true;
                    Engine?.CancelInteractionDrag();
                    return true;

                case MotionEventActions.Move:
                    if (_isPinching || _suppressNextUp)
                        return true;

                    float mx = e.GetX();
                    float my = e.GetY();
                    float mdx = mx - _lastTouchX;
                    float mdy = my - _lastTouchY;

                    if (!_isDragging)
                    {
                        float dist = (float)Math.Sqrt((mx - _downX) * (mx - _downX) + (my - _downY) * (my - _downY));
                        if (dist > _touchSlop)
                            _isDragging = true;
                    }

                    if (_isDragging)
                    {
                        Engine?.OnDrag(mdx, mdy);
                        _canvasView?.Invalidate();
                    }

                    _lastTouchX = mx;
                    _lastTouchY = my;
                    return true;

                case MotionEventActions.PointerUp:
                    return true;

                case MotionEventActions.Up:
                    if (_isPinching || _suppressNextUp)
                    {
                        _isPinching = false;
                        _isDragging = false;
                        _suppressNextUp = false;
                        return true;
                    }

                    if (!_isDragging)
                    {
                        Engine?.OnTap(_downX, _downY);
                        _canvasView?.Invalidate();
                    }

                    _isDragging = false;
                    return true;

                case MotionEventActions.Cancel:
                    _isPinching = false;
                    _isDragging = false;
                    _suppressNextUp = false;
                    return true;
            }

            return true;
        }

        public override void OnBackPressed()
        {
            if (Engine != null && Engine.HandleBackButton())
            {
                _canvasView?.Invalidate();
                return;
            }
            base.OnBackPressed();
        }

        private void ShowProfileDialog()
        {
            if (Engine == null) return;

            var scroll = new ScrollView(this);
            var root = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical
            };
            int pad = (int)(16 * Resources.DisplayMetrics.Density);
            root.SetPadding(pad, pad, pad, pad);

            var title = new TextView(this)
            {
                Text = $"Профиль: {Engine.Save.Nickname}",
                TextSize = 20f
            };
            title.SetTextColor(Color.Argb(255, 90, 50, 20));
            root.AddView(title);

            var info = new TextView(this)
            {
                Text = $"Google-аккаунт: {(string.IsNullOrEmpty(Engine.Save.GoogleAccount) ? "не привязан" : Engine.Save.GoogleAccount)}\n" +
                       $"Монеты: {Engine.Save.Coins}   Силы: {Engine.Save.Energy}/100\n" +
                       $"Очистка бани: осталось хлама {Engine.Save.BathTrashCount}",
                TextSize = 14f
            };
            info.SetPadding(0, pad / 2, 0, pad);
            root.AddView(info);

            Button AddBtn(string text, Action onClick)
            {
                var b = new Button(this) { Text = text };
                b.Click += (s, e) => onClick?.Invoke();
                var lp = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent,
                    ViewGroup.LayoutParams.WrapContent);
                lp.SetMargins(0, pad / 3, 0, pad / 3);
                root.AddView(b, lp);
                return b;
            }

            AddBtn("Войти через Google", SignInWithGoogle);
            AddBtn("Изменить ник", ChangeNickname);
            AddBtn("Загрузить фото из галереи", PickImageFromGallery);
            AddBtn("Выбрать аватар из персонажей", ShowCharacterAvatarPicker);
            AddBtn("Повторить вступительную кат-сцену", () =>
            {
                Engine.StartCutscene(true);
                _canvasView?.Invalidate();
            });

            var close = AddBtn("Закрыть", () => { });
            scroll.AddView(root);

            var dialog = new AlertDialog.Builder(this)
                .SetView(scroll)
                .Create();

            close.Click += (s, e) => dialog.Dismiss();
            dialog.Show();
        }

        private void SignInWithGoogle()
        {
            try
            {
                var am = AccountManager.Get(this);
                var intent = am.NewChooseAccountIntent(
                    null,
                    null,
                    new[] { "com.google" },
                    true,
                    null,
                    null,
                    null,
                    null);

                if (intent != null)
                {
                    StartActivityForResult(intent, RequestChooseAccount);
                }
                else
                {
                    ShowSimpleInputDialog("Вход через Google", "Введите Google-аккаунт (email)", Engine.Save.GoogleAccount,
                        value => Engine.SetGoogleAccount(value));
                }
            }
            catch
            {
                ShowSimpleInputDialog("Вход через Google", "Введите Google-аккаунт (email)", Engine.Save.GoogleAccount,
                    value => Engine.SetGoogleAccount(value));
            }
        }

        private void ChangeNickname()
        {
            ShowSimpleInputDialog("Изменить ник", "Новый никнейм", Engine.Save.Nickname,
                value => Engine.SetNickname(value));
        }

        private void ShowSimpleInputDialog(string title, string hint, string initialValue, Action<string> onSave)
        {
            var edit = new EditText(this)
            {
                Hint = hint,
                Text = initialValue ?? ""
            };

            new AlertDialog.Builder(this)
                .SetTitle(title)
                .SetView(edit)
                .SetPositiveButton("Сохранить", (s, e) =>
                {
                    var text = edit.Text?.Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        onSave?.Invoke(text);
                        _canvasView?.Invalidate();
                    }
                })
                .SetNegativeButton("Отмена", (s, e) => { })
                .Show();
        }

        private void PickImageFromGallery()
        {
            try
            {
                var intent = new Intent(Intent.ActionGetContent);
                intent.SetType("image/*");
                StartActivityForResult(intent, RequestPickImage);
            }
            catch (Exception ex)
            {
                Toast.MakeText(this, "Ошибка открытия галереи: " + ex.Message, ToastLength.Short)?.Show();
            }
        }

        private void ShowCharacterAvatarPicker()
        {
            var scroll = new ScrollView(this);
            var container = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical
            };
            int pad = (int)(12 * Resources.DisplayMetrics.Density);
            container.SetPadding(pad, pad, pad, pad);

            var title = new TextView(this)
            {
                Text = "Выберите персонажа (сетка спрайтов игры):",
                TextSize = 16f
            };
            container.AddView(title);

            var grid = new GridLayout(this);
            grid.ColumnCount = 5;
            grid.RowCount = 6;

            int count = Engine.SpriteCount;
            for (int i = 0; i < count; i++)
            {
                var img = new ImageView(this);
                int px = (int)(72 * Resources.DisplayMetrics.Density);
                var lp = new GridLayout.LayoutParams();
                lp.Width = px;
                lp.Height = px;
                lp.SetMargins(pad / 2, pad / 2, pad / 2, pad / 2);
                img.LayoutParameters = lp;
                img.SetScaleType(ImageView.ScaleType.FitCenter);
                img.SetPadding(pad / 2, pad / 2, pad / 2, pad / 2);

                try
                {
                    using var stream = Assets.Open($"sprite_{i}.png");
                    using var bmp = BitmapFactory.DecodeStream(stream);
                    if (bmp != null)
                        img.SetImageBitmap(bmp);
                }
                catch { }

                if (Engine.Save.AvatarType == i)
                {
                    img.SetBackgroundColor(Color.Argb(120, 255, 200, 80));
                }

                int spriteIndex = i;
                img.Click += (s, e) =>
                {
                    Engine.SetSpriteAvatar(spriteIndex);
                    _canvasView?.Invalidate();
                    Toast.MakeText(this, $"Аватар выбран: персонаж #{spriteIndex}", ToastLength.Short)?.Show();
                };

                grid.AddView(img);
            }

            container.AddView(grid);
            scroll.AddView(container);

            new AlertDialog.Builder(this)
                .SetTitle("Аватар из персонажей")
                .SetView(scroll)
                .SetPositiveButton("Закрыть", (s, e) => { })
                .Show();
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
        {
            base.OnActivityResult(requestCode, resultCode, data);

            if (resultCode != Result.Ok)
                return;

            if (requestCode == RequestChooseAccount)
            {
                if (data != null)
                {
                    var accountName = data.GetStringExtra("authAccount");
                    if (!string.IsNullOrEmpty(accountName))
                    {
                        Engine.SetGoogleAccount(accountName);
                        Toast.MakeText(this, $"Google-аккаунт привязан: {accountName}", ToastLength.Short)?.Show();
                        _canvasView?.Invalidate();
                    }
                }
            }
            else if (requestCode == RequestPickImage)
            {
                if (data?.Data != null)
                {
                    try
                    {
                        using var stream = ContentResolver.OpenInputStream(data.Data);
                        if (stream == null) return;

                        using var original = BitmapFactory.DecodeStream(stream);
                        if (original == null) return;

                        int size = Math.Min(original.Width, original.Height);
                        int left = (original.Width - size) / 2;
                        int top = (original.Height - size) / 2;

                        using var square = Bitmap.CreateBitmap(original, left, top, size, size);
                        using var scaled = Bitmap.CreateScaledBitmap(square, 256, 256, true);

                        var destPath = Path.Combine(FilesDir.AbsolutePath, "avatar_custom.png");
                        using (var fs = File.Create(destPath))
                        {
                            scaled.Compress(Bitmap.CompressFormat.Png, 100, fs);
                        }

                        Engine.SetCustomAvatar(destPath);
                        _canvasView?.Invalidate();
                        Toast.MakeText(this, "Фото профиля обновлено!", ToastLength.Short)?.Show();
                    }
                    catch (Exception ex)
                    {
                        Toast.MakeText(this, "Ошибка обрезки фото: " + ex.Message, ToastLength.Short)?.Show();
                    }
                }
            }
        }
    }
}
