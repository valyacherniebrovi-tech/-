using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Android.Content.Res;
using SkiaSharp;

namespace StoroCompany.Dacha
{
    public class GardenBedState
    {
        public int Stage { get; set; } // 0=empty, 1=seeded/needs water, 2=growing, 3=ready
        public float Timer { get; set; }
    }

    public class SaveData
    {
        public string Nickname { get; set; } = "Дачник";
        public string GoogleAccount { get; set; } = "";
        public int AvatarType { get; set; } = 8; // индекс спрайта, -1 = фото из галереи
        public int Coins { get; set; } = 150;
        public int Energy { get; set; } = 100;
        public int BathTrashCount { get; set; } = 3;
        public int CarriedTrash { get; set; } = 0;
        public bool HasWaterCan { get; set; } = false;
        public bool CutsceneWatched { get; set; } = false;
        public List<GardenBedState> Beds { get; set; } = new List<GardenBedState>();
        public float TreeTimer { get; set; } = 0f;
        public int TreeFruitReady { get; set; } = 2;
    }

    public enum GamePhase
    {
        Splash,
        Loading,
        IntroCutscene,
        Gameplay
    }

    public class DoorOpening
    {
        public string Name { get; set; }
        public SKRect RelRect { get; set; }
        public bool HingeOnLeft { get; set; }
        public float Open { get; set; }
        public float Target { get; set; }
        public float AutoCloseTimer { get; set; }

        public DoorOpening(string name, SKRect relRect, bool hingeOnLeft = true)
        {
            Name = name;
            RelRect = relRect;
            HingeOnLeft = hingeOnLeft;
        }
    }

    public class GameEngine : IDisposable
    {
        private readonly AssetManager _assets;
        private readonly string _filesDir;
        private readonly string _savePath;

        public SaveData Save { get; private set; } = new SaveData();

        public Action OnStartMusic { get; set; }
        public Action OnOpenProfile { get; set; }

        private const int TotalSprites = 29;
        public int SpriteCount => TotalSprites;

        private SKBitmap _mapBitmap;
        private SKBitmap _logoBitmap;
        private SKBitmap _loadingBgBitmap;
        private SKBitmap _customAvatarBitmap;
        private SKBitmap[] _sprites = new SKBitmap[TotalSprites];

        private GamePhase _phase = GamePhase.Splash;
        private float _phaseTimer = 0f;

        // Loading
        private readonly Queue<Action> _loadQueue = new Queue<Action>();
        private int _totalLoadSteps = 0;
        private int _completedLoadSteps = 0;
        private float _loadingProgress = 0f;
        private float _loadingMinTime = 1.8f;
        private readonly string[] _tips =
        {
            "Совет: Нажмите на баню сверху, чтобы забрать хлам и отнести его в зелёный контейнер слева внизу.",
            "Совет: В центре участка можно набрать воды для ускоренного полива грядок.",
            "Совет: Добрый сосед за правым забором всегда угостит монетами и даст совет!",
            "Совет: В главном доме можно восстановить силы и испечь ароматные пироги за монеты.",
            "Совет: Яблоки и сливы созревают на деревьях внизу участка — не забывайте собирать урожай.",
            "Совет: Двумя пальцами можно приближать и отдалять карту дачи."
        };
        private int _currentTipIndex = 0;
        private float _tipSwitchTimer = 0f;

        // Camera
        private float _viewW, _viewH, _density = 1f;
        private float _camZoom = 1.0f;
        private float _panX = 0f, _panY = 0f;

        // Doors: 0=top gate, 1=bottom gates, 2=bathhouse door, 3=house door
        private readonly DoorOpening[] _doors =
        {
            new DoorOpening("Верхняя калитка", new SKRect(0.205f, 0.105f, 0.285f, 0.165f), true),
            new DoorOpening("Нижние ворота", new SKRect(0.145f, 0.745f, 0.335f, 0.845f), true),
            new DoorOpening("Дверь бани", new SKRect(0.532f, 0.185f, 0.578f, 0.268f), true),
            new DoorOpening("Дверь дома", new SKRect(0.355f, 0.335f, 0.392f, 0.425f), true)
        };

        // Garden beds (6)
        private readonly SKRect[] _bedRects =
        {
            new SKRect(0.715f, 0.265f, 0.785f, 0.315f),
            new SKRect(0.805f, 0.265f, 0.875f, 0.315f),
            new SKRect(0.715f, 0.335f, 0.785f, 0.385f),
            new SKRect(0.805f, 0.335f, 0.875f, 0.385f),
            new SKRect(0.715f, 0.405f, 0.785f, 0.455f),
            new SKRect(0.805f, 0.405f, 0.875f, 0.455f)
        };

        // Cutscene
        private class CutsceneLine
        {
            public string Speaker;
            public int SpriteIndex;
            public string Text;
            public float Time;
        }

        private readonly CutsceneLine[] _cutsceneLines =
        {
            new CutsceneLine { Speaker = "Дедушка", SpriteIndex = 2, Text = "Вот мы и на даче! Сколько лет тут не были...", Time = 0.4f },
            new CutsceneLine { Speaker = "Бабушка", SpriteIndex = 3, Text = "Ох, и заросло всё! Баня хламом забита, грядки пустые.", Time = 2.9f },
            new CutsceneLine { Speaker = "Рыжий кот", SpriteIndex = 8, Text = "Мяу! Зато воздух свежий и тишина!", Time = 5.4f },
            new CutsceneLine { Speaker = "Дедушка", SpriteIndex = 2, Text = "Ничего, сейчас наведём порядок! Вынесем хлам из бани в зелёный контейнер.", Time = 7.9f },
            new CutsceneLine { Speaker = "Бабушка", SpriteIndex = 3, Text = "Потом посадим овощи, польём грядки и испечём пироги!", Time = 10.6f },
            new CutsceneLine { Speaker = "Рыжий кот", SpriteIndex = 8, Text = "Ура! Начинаем дачную жизнь!", Time = 13.2f }
        };

        private float _cutsceneTime = 0f;
        private SKRect _skipButtonRect;

        // Gameplay state
        private SKPoint _playerRelPos = new SKPoint(0.36f, 0.45f);
        private SKPoint _playerTargetRelPos = new SKPoint(0.36f, 0.45f);
        private float _playerWalkPhase = 0f;
        private bool _playerFlip = false;

        private SKPoint _tapRippleRel;
        private float _tapRippleTimer = 0f;

        private float _neighborCooldown = 0f;
        private float _autoSaveTimer = 0f;

        // Toast & Modal
        private string _toastText = "";
        private float _toastTimer = 0f;

        private bool _modalVisible = false;
        private string _modalTitle = "";
        private string _modalText = "";
        private readonly List<(string Label, Action OnClick)> _modalButtons = new List<(string, Action)>();
        private readonly List<(SKRect Rect, Action OnClick)> _modalButtonRects = new List<(SKRect, Action)>();

        private SKTypeface _typefaceBold;
        private SKTypeface _typefaceRegular;

        public GameEngine(AssetManager assets, string filesDir)
        {
            _assets = assets;
            _filesDir = filesDir;
            _savePath = Path.Combine(_filesDir, "dacha_save.json");

            _typefaceBold = SKTypeface.FromFamilyName("sans-serif",
                new SKFontStyle(SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright));
            _typefaceRegular = SKTypeface.FromFamilyName("sans-serif",
                new SKFontStyle(SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright));

            LoadSave();
            LoadCustomAvatarIfExists();

            // Base assets for splash/loading
            _logoBitmap = LoadBitmapSafe("storo_logo.png");
            _loadingBgBitmap = LoadBitmapSafe("loading_bg.png");

            BuildLoadQueue();

            _phase = GamePhase.Splash;
            _phaseTimer = 0f;
        }

        private SKBitmap LoadBitmapSafe(string assetName)
        {
            try
            {
                using var stream = _assets.Open(assetName);
                return SKBitmap.Decode(stream);
            }
            catch
            {
                return null;
            }
        }

        private void LoadCustomAvatarIfExists()
        {
            try
            {
                var path = Path.Combine(_filesDir, "avatar_custom.png");
                if (File.Exists(path))
                {
                    _customAvatarBitmap = SKBitmap.Decode(path);
                }
            }
            catch { }
        }

        private void LoadSave()
        {
            try
            {
                if (File.Exists(_savePath))
                {
                    var json = File.ReadAllText(_savePath);
                    var data = JsonSerializer.Deserialize<SaveData>(json);
                    if (data != null)
                        Save = data;
                }
            }
            catch
            {
                Save = new SaveData();
            }

            if (Save.Beds == null || Save.Beds.Count != 6)
            {
                Save.Beds = new List<GardenBedState>();
                for (int i = 0; i < 6; i++)
                    Save.Beds.Add(new GardenBedState());
            }

            if (Save.AvatarType < -1 || Save.AvatarType >= TotalSprites)
                Save.AvatarType = 8;

            Save.Energy = Math.Clamp(Save.Energy, 0, 100);
            Save.BathTrashCount = Math.Clamp(Save.BathTrashCount, 0, 3);
            Save.CarriedTrash = Math.Clamp(Save.CarriedTrash, 0, 1);
        }

        public void SaveGame()
        {
            try
            {
                var json = JsonSerializer.Serialize(Save, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_savePath, json);
            }
            catch { }
        }

        public void OnPause()
        {
            SaveGame();
        }

        public void Dispose()
        {
            SaveGame();
            _mapBitmap?.Dispose();
            _logoBitmap?.Dispose();
            _loadingBgBitmap?.Dispose();
            _customAvatarBitmap?.Dispose();
            if (_sprites != null)
            {
                foreach (var s in _sprites)
                    s?.Dispose();
            }
            _typefaceBold?.Dispose();
            _typefaceRegular?.Dispose();
        }

        private void BuildLoadQueue()
        {
            _loadQueue.Clear();
            _totalLoadSteps = 1 + TotalSprites;
            _completedLoadSteps = 0;

            _loadQueue.Enqueue(() =>
            {
                _mapBitmap = LoadBitmapSafe("dacha_map.png");
            });

            for (int i = 0; i < TotalSprites; i++)
            {
                int idx = i;
                _loadQueue.Enqueue(() =>
                {
                    _sprites[idx] = LoadBitmapSafe($"sprite_{idx}.png");
                });
            }
        }

        public void StartCutscene(bool force = false)
        {
            if (!force && Save.CutsceneWatched)
            {
                _phase = GamePhase.Gameplay;
                return;
            }

            _modalVisible = false;
            _phase = GamePhase.IntroCutscene;
            _cutsceneTime = 0f;
            _doors[0].Open = 0f;
            _doors[0].Target = 1f;
            _doors[0].AutoCloseTimer = 0f;
            CloseModal();
        }

        private void FinishCutscene()
        {
            Save.CutsceneWatched = true;
            SaveGame();
            _doors[0].Target = 0f;
            _doors[0].AutoCloseTimer = 2.5f;
            _phase = GamePhase.Gameplay;
        }

        public void SetNickname(string nick)
        {
            if (!string.IsNullOrWhiteSpace(nick))
            {
                Save.Nickname = nick.Trim();
                SaveGame();
            }
        }

        public void SetGoogleAccount(string account)
        {
            Save.GoogleAccount = account ?? "";
            SaveGame();
        }

        public void SetSpriteAvatar(int spriteIndex)
        {
            if (spriteIndex >= 0 && spriteIndex < TotalSprites)
            {
                Save.AvatarType = spriteIndex;
                SaveGame();
            }
        }

        public void SetCustomAvatar(string path)
        {
            try
            {
                _customAvatarBitmap?.Dispose();
                _customAvatarBitmap = SKBitmap.Decode(path);
                Save.AvatarType = -1;
                SaveGame();
            }
            catch { }
        }

        // ---------- UPDATE ----------

        public void Update(float dt)
        {
            _phaseTimer += dt;

            if (_toastTimer > 0f)
                _toastTimer = Math.Max(0f, _toastTimer - dt);

            if (_tapRippleTimer > 0f)
                _tapRippleTimer = Math.Max(0f, _tapRippleTimer - dt);

            // Doors animation
            foreach (var door in _doors)
            {
                if (door.Open < door.Target)
                    door.Open = Math.Min(door.Target, door.Open + dt * 3.5f);
                else if (door.Open > door.Target)
                    door.Open = Math.Max(door.Target, door.Open - dt * 3.5f);

                if (door.AutoCloseTimer > 0f)
                {
                    door.AutoCloseTimer -= dt;
                    if (door.AutoCloseTimer <= 0f)
                        door.Target = 0f;
                }
            }

            if (_phase == GamePhase.Splash)
            {
                UpdateSplash(dt);
            }
            else if (_phase == GamePhase.Loading)
            {
                UpdateLoading(dt);
            }
            else if (_phase == GamePhase.IntroCutscene)
            {
                UpdateCutscene(dt);
            }
            else if (_phase == GamePhase.Gameplay)
            {
                UpdateGameplay(dt);
            }
        }

        private void UpdateSplash(float dt)
        {
            // 2.4 seconds total: fade in 0.7, hold 1.0, fade out 0.7
            if (_phaseTimer >= 2.4f)
            {
                _phase = GamePhase.Loading;
                _phaseTimer = 0f;
                _loadingProgress = 0f;
                _completedLoadSteps = 0;
                _currentTipIndex = 0;
                _tipSwitchTimer = 0f;
            }
        }

        private void UpdateLoading(float dt)
        {
            _tipSwitchTimer += dt;
            if (_tipSwitchTimer >= 2.5f)
            {
                _tipSwitchTimer = 0f;
                _currentTipIndex = (_currentTipIndex + 1) % _tips.Length;
            }

            // Process load queue smoothly (2 steps per frame until done)
            int stepsThisFrame = 0;
            while (stepsThisFrame < 2 && _loadQueue.Count > 0)
            {
                var action = _loadQueue.Dequeue();
                action?.Invoke();
                _completedLoadSteps++;
                stepsThisFrame++;
            }

            float realProgress = _totalLoadSteps > 0
                ? (float)_completedLoadSteps / _totalLoadSteps
                : 1f;

            float timeProgress = Math.Min(1f, _phaseTimer / _loadingMinTime);
            float targetProgress = Math.Min(realProgress, timeProgress);
            _loadingProgress = Math.Max(_loadingProgress, Math.Min(1f, targetProgress));

            if (_loadQueue.Count == 0 && _phaseTimer >= _loadingMinTime)
            {
                _loadingProgress = 1f;
                OnStartMusic?.Invoke();

                if (!Save.CutsceneWatched)
                    StartCutscene();
                else
                    _phase = GamePhase.Gameplay;
            }
        }

        private void UpdateCutscene(float dt)
        {
            _cutsceneTime += dt;

            // Top gate open while entering, then auto close
            if (_cutsceneTime < 7.5f)
            {
                _doors[0].Target = 1f;
                _doors[0].AutoCloseTimer = 0f;
            }
            else if (_doors[0].Target > 0.5f)
            {
                _doors[0].Target = 0f;
                _doors[0].AutoCloseTimer = 3f;
            }

            float endTime = _cutsceneLines[_cutsceneLines.Length - 1].Time + 4.5f;
            if (_cutsceneTime >= endTime)
            {
                FinishCutscene();
            }
        }

        private void UpdateGameplay(float dt)
        {
            // Player character smooth movement
            float dx = _playerTargetRelPos.X - _playerRelPos.X;
            float dy = _playerTargetRelPos.Y - _playerRelPos.Y;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);

            if (dist > 0.004f)
            {
                float speed = 0.22f; // relative map units per second
                float step = Math.Min(dist, speed * dt);
                _playerRelPos = new SKPoint(
                    _playerRelPos.X + dx / dist * step,
                    _playerRelPos.Y + dy / dist * step
                );
                if (Math.Abs(dx) > 0.001f)
                    _playerFlip = dx < 0f;

                _playerWalkPhase += dt * 11f;
            }
            else
            {
                _playerWalkPhase = 0f;
            }

            // Garden beds growth
            foreach (var bed in Save.Beds)
            {
                if (bed.Stage == 2)
                {
                    bed.Timer += dt;
                    float need = Save.HasWaterCan ? 7f : 12f;
                    if (bed.Timer >= need)
                    {
                        bed.Stage = 3;
                        bed.Timer = 0f;
                    }
                }
            }

            // Trees fruit ripening
            Save.TreeTimer += dt;
            if (Save.TreeFruitReady < 4 && Save.TreeTimer >= 15f)
            {
                Save.TreeTimer = 0f;
                Save.TreeFruitReady++;
            }

            if (_neighborCooldown > 0f)
                _neighborCooldown = Math.Max(0f, _neighborCooldown - dt);

            _autoSaveTimer += dt;
            if (_autoSaveTimer >= 10f)
            {
                _autoSaveTimer = 0f;
                SaveGame();
            }
        }

        // ---------- TOUCH / CAMERA ----------

        public void CancelInteractionDrag()
        {
            // Блокируем случайные нажатия и сдвиги во время пинч-зума
        }

        public void OnDrag(float dx, float dy)
        {
            _panX += dx;
            _panY += dy;
            ClampPan();
        }

        public void OnPinchZoom(float scaleFactor, float focusX, float focusY)
        {
            if (_viewW <= 0 || _viewH <= 0 || _mapBitmap == null)
                return;

            var mapFocus = ScreenToMap(focusX, focusY);
            _camZoom = Math.Clamp(_camZoom * scaleFactor, 1.0f, 2.5f);

            float scale = CurrentScale;
            float mw = _mapBitmap.Width * scale;
            float mh = _mapBitmap.Height * scale;

            float cx = focusX + mw * (0.5f - mapFocus.X);
            float cy = focusY + mh * (0.5f - mapFocus.Y);

            _panX = cx - _viewW * 0.5f;
            _panY = cy - _viewH * 0.5f;
            ClampPan();
        }

        private float BaseMapScale => (_mapBitmap != null && _viewW > 0 && _viewH > 0)
            ? Math.Min(_viewW / (float)_mapBitmap.Width, _viewH / (float)_mapBitmap.Height)
            : 1f;

        private float CurrentScale => BaseMapScale * _camZoom;

        private SKRect GetMapScreenRect()
        {
            float scale = CurrentScale;
            float mw = (_mapBitmap?.Width ?? 1000) * scale;
            float mh = (_mapBitmap?.Height ?? 1000) * scale;
            float cx = _viewW * 0.5f + _panX;
            float cy = _viewH * 0.5f + _panY;
            return new SKRect(cx - mw * 0.5f, cy - mh * 0.5f, cx + mw * 0.5f, cy + mh * 0.5f);
        }

        private SKPoint MapToScreen(float rx, float ry)
        {
            var r = GetMapScreenRect();
            return new SKPoint(r.Left + rx * r.Width, r.Top + ry * r.Height);
        }

        private SKPoint ScreenToMap(float sx, float sy)
        {
            var r = GetMapScreenRect();
            if (r.Width <= 0 || r.Height <= 0)
                return new SKPoint(0.5f, 0.5f);
            return new SKPoint((sx - r.Left) / r.Width, (sy - r.Top) / r.Height);
        }

        private void ClampPan()
        {
            if (_viewW <= 0 || _viewH <= 0 || _mapBitmap == null)
                return;

            float scale = CurrentScale;
            float mw = _mapBitmap.Width * scale;
            float mh = _mapBitmap.Height * scale;

            float maxPanX = Math.Max(0f, (mw - _viewW) * 0.5f);
            float maxPanY = Math.Max(0f, (mh - _viewH) * 0.5f);

            _panX = Math.Clamp(_panX, -maxPanX, maxPanX);
            _panY = Math.Clamp(_panY, -maxPanY, maxPanY);
        }

        public bool HandleBackButton()
        {
            if (_modalVisible)
            {
                CloseModal();
                return true;
            }

            if (_phase == GamePhase.IntroCutscene)
            {
                FinishCutscene();
                return true;
            }

            return false;
        }

        public void OnTap(float sx, float sy)
        {
            if (_phase == GamePhase.Loading)
                return;

            if (_phase == GamePhase.Splash)
                return;

            if (_phase == GamePhase.IntroCutscene)
            {
                if (_skipButtonRect.Contains(sx, sy))
                {
                    FinishCutscene();
                    return;
                }

                int cur = GetCurrentCutsceneLineIndex();
                if (cur < _cutsceneLines.Length - 1)
                    _cutsceneTime = _cutsceneLines[cur + 1].Time;
                else
                    FinishCutscene();
                return;
            }

            // Gameplay phase
            // Profile button (top-left)
            float d = _density;
            var profileRect = new SKRect(12f * d, 12f * d, 240f * d, 74f * d);
            if (profileRect.Contains(sx, sy))
            {
                OnOpenProfile?.Invoke();
                return;
            }

            // Modal dialog
            if (_modalVisible)
            {
                foreach (var btn in _modalButtonRects)
                {
                    if (btn.Rect.Contains(sx, sy))
                    {
                        btn.OnClick?.Invoke();
                        return;
                    }
                }
                return;
            }

            var rel = ScreenToMap(sx, sy);
            if (rel.X < -0.05f || rel.X > 1.05f || rel.Y < -0.05f || rel.Y > 1.05f)
                return;

            _playerTargetRelPos = new SKPoint(
                Math.Clamp(rel.X, 0.06f, 0.94f),
                Math.Clamp(rel.Y, 0.08f, 0.92f));
            _tapRippleRel = rel;
            _tapRippleTimer = 0.45f;

            // 1. Bathhouse
            if (Dist(rel, 0.55f, 0.22f) < 0.11f ||
                Dist(rel, 0.55f, 0.20f) < 0.12f ||
                _doors[2].RelRect.Contains(rel.X, rel.Y))
            {
                OpenDoorBriefly(2, 6f);
                HandleBathhouseClick();
                return;
            }

            // 2. Green trash bin
            if (Dist(rel, 0.11f, 0.65f) < 0.08f)
            {
                HandleTrashBinClick();
                return;
            }

            // 3. Bottom large gates
            if (_doors[1].RelRect.Contains(rel.X, rel.Y) || Dist(rel, 0.24f, 0.80f) < 0.10f)
            {
                ToggleDoor(1);
                ShowToast(_doors[1].Target > 0.5f ? "Нижние ворота открыты!" : "Нижние ворота закрыты.");
                return;
            }

            // 4. Top-left gate
            if (_doors[0].RelRect.Contains(rel.X, rel.Y) || Dist(rel, 0.24f, 0.13f) < 0.075f)
            {
                ToggleDoor(0);
                ShowToast(_doors[0].Target > 0.5f ? "Верхняя калитка открыта!" : "Верхняя калитка закрыта.");
                return;
            }

            // 5. Main house
            if (_doors[3].RelRect.Contains(rel.X, rel.Y) ||
                Dist(rel, 0.36f, 0.37f) < 0.14f)
            {
                OpenDoorBriefly(3, 6f);
                ShowHouseMenu();
                return;
            }

            // 6. Center water source (campfire, barrels, bathtub)
            if (Dist(rel, 0.60f, 0.37f) < 0.10f)
            {
                HandleWaterSourceClick();
                return;
            }

            // 7. 6 Garden beds
            for (int i = 0; i < _bedRects.Length; i++)
            {
                if (_bedRects[i].InflateCopy(0.018f).Contains(rel.X, rel.Y))
                {
                    HandleGardenBedClick(i);
                    return;
                }
            }

            // 8. Apple & plum trees
            if (Dist(rel, 0.65f, 0.62f) < 0.16f ||
                Dist(rel, 0.52f, 0.63f) < 0.11f ||
                Dist(rel, 0.75f, 0.62f) < 0.11f)
            {
                HandleTreesClick();
                return;
            }

            // 9. Neighbor behind right fence
            if (Dist(rel, 0.96f, 0.36f) < 0.085f)
            {
                HandleNeighborClick();
                return;
            }

            ShowToast("Нажмите на баню, контейнер, грядки, дом, деревья или соседа.");
        }

        private static float Dist(SKPoint p, float x, float y)
        {
            float dx = p.X - x;
            float dy = p.Y - y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private void ToggleDoor(int idx)
        {
            if (idx < 0 || idx >= _doors.Length) return;
            var door = _doors[idx];
            if (door.Target > 0.5f)
            {
                door.Target = 0f;
                door.AutoCloseTimer = 0f;
            }
            else
            {
                door.Target = 1f;
                door.AutoCloseTimer = 5f;
            }
        }

        private void OpenDoorBriefly(int idx, float seconds)
        {
            if (idx < 0 || idx >= _doors.Length) return;
            _doors[idx].Target = 1f;
            _doors[idx].AutoCloseTimer = seconds;
        }

        // ---------- INTERACTIONS ----------

        private void HandleBathhouseClick()
        {
            if (Save.CarriedTrash > 0)
            {
                ShowToast("Руки заняты хламом! Отнесите его в зелёный контейнер слева внизу.");
                return;
            }

            if (Save.BathTrashCount > 0)
            {
                Save.BathTrashCount--;
                Save.CarriedTrash = 1;
                SaveGame();
                ShowToast($"Взяли хлам из бани (осталось {Save.BathTrashCount}). Отнесите в зелёный контейнер!");
            }
            else
            {
                Save.Energy = Math.Min(100, Save.Energy + 10);
                SaveGame();
                ShowToast("В бане чисто и тепло! Отдохнули: +10 сил.");
            }
        }

        private void HandleTrashBinClick()
        {
            if (Save.CarriedTrash > 0)
            {
                Save.CarriedTrash = 0;
                Save.Coins += 15;
                string msg = "Хлам выброшен в контейнер! +15 монет.";
                if (Save.BathTrashCount == 0)
                {
                    Save.Coins += 50;
                    msg += " Баня полностью очищена! Бонус +50 монет!";
                }
                SaveGame();
                ShowToast(msg);
            }
            else if (Save.BathTrashCount > 0)
            {
                ShowToast("Контейнер пуст. Сначала возьмите хлам в бане сверху в центре.");
            }
            else
            {
                ShowToast("Контейнер ждёт мусор, но баня уже очищена!");
            }
        }

        private void HandleWaterSourceClick()
        {
            Save.HasWaterCan = true;
            SaveGame();
            ShowToast("Набрали воды из ванны и бочек! Теперь полив грядок ускоряет рост.");
        }

        private void HandleGardenBedClick(int idx)
        {
            if (idx < 0 || idx >= Save.Beds.Count) return;
            var bed = Save.Beds[idx];

            if (bed.Stage == 0)
            {
                int cost = 5;
                if (Save.Coins < cost)
                {
                    ShowToast("Нужно 5 монет на семена! Вынесите хлам, соберите фрукты или навестите соседа.");
                    return;
                }
                Save.Coins -= cost;
                bed.Stage = 1;
                bed.Timer = 0f;
                SaveGame();
                ShowToast("Посадили семена на грядке! Теперь полейте её.");
            }
            else if (bed.Stage == 1)
            {
                bed.Stage = 2;
                bed.Timer = 0f;
                Save.Energy = Math.Max(0, Save.Energy - 2);
                SaveGame();
                ShowToast(Save.HasWaterCan
                    ? "Полили грядку водой из центра! Овощи растут быстрее."
                    : "Полили грядку! Овощи начали расти.");
            }
            else if (bed.Stage == 2)
            {
                float need = Save.HasWaterCan ? 7f : 12f;
                if (bed.Timer >= need)
                {
                    bed.Stage = 3;
                    bed.Timer = 0f;
                    SaveGame();
                    ShowToast("Овощи созрели! Нажмите ещё раз для сбора урожая.");
                }
                else
                {
                    float left = Math.Max(0f, need - bed.Timer);
                    ShowToast($"Овощи растут... Осталось около {(int)Math.Ceiling(left)} сек.");
                }
            }
            else if (bed.Stage == 3)
            {
                bed.Stage = 0;
                bed.Timer = 0f;
                Save.Coins += 30;
                Save.Energy = Math.Max(0, Save.Energy - 3);
                SaveGame();
                ShowToast("Собрали урожай! +30 монет.");
            }
        }

        private void HandleTreesClick()
        {
            if (Save.TreeFruitReady > 0)
            {
                int gain = Save.TreeFruitReady * 15;
                Save.Coins += gain;
                Save.TreeFruitReady = 0;
                Save.TreeTimer = 0f;
                SaveGame();
                ShowToast($"Собрали яблоки и сливы! +{gain} монет.");
            }
            else
            {
                ShowToast("Фрукты ещё созревают на деревьях. Загляните чуть позже!");
            }
        }

        private void HandleNeighborClick()
        {
            if (_neighborCooldown <= 0f)
            {
                _neighborCooldown = 25f;
                Save.Coins += 15;
                SaveGame();
                ShowDialogModal(
                    "Добрый сосед",
                    "«Здравствуй, дорогой! Держи гостинец — 15 монет. Советую сначала очистить баню, потом посадить овощи и испечь пироги!»",
                    ("Спасибо!", CloseModal));
            }
            else
            {
                ShowDialogModal(
                    "Добрый сосед",
                    "«Заходи чуть позже, я ещё готовлю угощение!»",
                    ("Хорошо", CloseModal));
            }
        }

        private void ShowHouseMenu()
        {
            SaveGame();
            ShowDialogModal(
                "Главный дом",
                $"Силы: {Save.Energy}/100. Монеты: {Save.Coins}.\nЗдесь можно восстановить силы и испечь пироги за монеты.",
                ("Отдохнуть (+50 сил)", () =>
                {
                    Save.Energy = Math.Min(100, Save.Energy + 50);
                    SaveGame();
                    CloseModal();
                    ShowToast("Отдохнули в доме: +50 сил!");
                }),
                ("Испечь пирог (10 сил -> +25 монет)", () =>
                {
                    if (Save.Energy < 10)
                    {
                        ShowToast("Мало сил для выпечки! Сначала отдохните.");
                        return;
                    }
                    Save.Energy -= 10;
                    Save.Coins += 25;
                    SaveGame();
                    CloseModal();
                    ShowToast("Испечён ароматный пирог! +25 монет.");
                }),
                ("Закрыть", CloseModal));
        }

        // ---------- MODAL & TOAST ----------

        private void ShowToast(string text)
        {
            _toastText = text ?? "";
            _toastTimer = 3.2f;
        }

        private void ShowDialogModal(string title, string text, params (string Label, Action OnClick)[] buttons)
        {
            _modalTitle = title ?? "";
            _modalText = text ?? "";
            _modalButtons.Clear();
            _modalButtonRects.Clear();
            if (buttons != null)
            {
                foreach (var b in buttons)
                    _modalButtons.Add(b);
            }
            _modalVisible = true;
        }

        private void CloseModal()
        {
            _modalVisible = false;
            _modalButtons.Clear();
            _modalButtonRects.Clear();
        }

        private int GetCurrentCutsceneLineIndex()
        {
            int idx = 0;
            for (int i = 0; i < _cutsceneLines.Length; i++)
            {
                if (_cutsceneTime >= _cutsceneLines[i].Time)
                    idx = i;
            }
            return idx;
        }

        // ---------- RENDER ----------

        public void Render(SKCanvas canvas, int width, int height, float density)
        {
            if (canvas == null) return;

            _viewW = width;
            _viewH = height;
            _density = density <= 0 ? 1f : density;

            canvas.Clear(new SKColor(0xFF7BC6F0));

            if (_phase == GamePhase.Splash)
            {
                RenderSplash(canvas, width, height);
                return;
            }

            if (_phase == GamePhase.Loading)
            {
                RenderLoading(canvas, width, height);
                return;
            }

            if (_phase == GamePhase.IntroCutscene)
            {
                RenderGameplayBase(canvas, width, height);
                RenderCutsceneOverlay(canvas, width, height);
                return;
            }

            RenderGameplayBase(canvas, width, height);
            RenderGameplayHud(canvas, width, height);
            RenderModal(canvas, width, height);
            RenderToast(canvas, width, height);
        }

        private void RenderSplash(SKCanvas canvas, int width, int height)
        {
            using var bg = new SKPaint { Color = new SKColor(0xFFFFFFFF) };
            canvas.DrawRect(0, 0, width, height, bg);

            float alpha = 1f;
            if (_phaseTimer < 0.7f)
                alpha = _phaseTimer / 0.7f;
            else if (_phaseTimer > 1.7f)
                alpha = Math.Max(0f, 1f - (_phaseTimer - 1.7f) / 0.7f);

            byte a = (byte)(Math.Clamp(alpha, 0f, 1f) * 255f);

            if (_logoBitmap != null)
            {
                float targetW = width * 0.82f;
                float targetH = targetW * _logoBitmap.Height / Math.Max(1, _logoBitmap.Width);
                if (targetH > height * 0.45f)
                {
                    targetH = height * 0.45f;
                    targetW = targetH * _logoBitmap.Width / Math.Max(1, _logoBitmap.Height);
                }

                var dest = new SKRect(
                    width * 0.5f - targetW * 0.5f,
                    height * 0.5f - targetH * 0.5f,
                    width * 0.5f + targetW * 0.5f,
                    height * 0.5f + targetH * 0.5f);

                using var paint = new SKPaint
                {
                    IsAntialias = true,
                    Color = SKColors.White.WithAlpha(a),
                    FilterQuality = SKFilterQuality.High
                };
                canvas.DrawBitmap(_logoBitmap, new SKRect(0, 0, _logoBitmap.Width, _logoBitmap.Height), dest, paint);
            }
            else
            {
                using var tp = new SKPaint
                {
                    Color = new SKColor(0xFF333333).WithAlpha(a),
                    TextSize = 44f * _density,
                    Typeface = _typefaceBold,
                    TextAlign = SKTextAlign.Center,
                    IsAntialias = true
                };
                canvas.DrawText("StoroCompany", width * 0.5f, height * 0.52f, tp);
            }
        }

        private void RenderLoading(SKCanvas canvas, int width, int height)
        {
            if (_loadingBgBitmap != null)
                DrawCenterCropBitmap(canvas, _loadingBgBitmap, new SKRect(0, 0, width, height));
            else
            {
                using var bg = new SKPaint
                {
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(0, 0), new SKPoint(0, height),
                        new[] { new SKColor(0xFF7BC6F0), new SKColor(0xFFA8E063) },
                        null,
                        SKShaderTileMode.Clamp)
                };
                canvas.DrawRect(0, 0, width, height, bg);
            }

            // Затемнение снизу для читаемости
            using (var shade = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, height * 0.55f), new SKPoint(0, height),
                    new[] { new SKColor(0x00000000), new SKColor(0xB0000000) },
                    null,
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRect(0, height * 0.55f, width, height * 0.45f, shade);
            }

            float d = _density;
            float barW = width * 0.78f;
            float barH = Math.Max(28f * d, 36f);
            float barX = (width - barW) * 0.5f;
            float barY = height - 118f * d;

            // Wooden panel behind bar
            var panel = new SKRect(barX - 18f * d, barY - 52f * d, barX + barW + 18f * d, barY + barH + 24f * d);
            DrawPlayrixPanel(canvas, panel, 22f * d);

            // Progress fill
            var innerBar = new SKRect(barX, barY, barX + barW, barY + barH);
            using (var bgPaint = new SKPaint
            {
                Color = new SKColor(0xFF3B2314),
                IsAntialias = true
            })
            {
                canvas.DrawRoundRect(innerBar, barH * 0.5f, barH * 0.5f, bgPaint);
            }

            float fillW = Math.Max(barH, barW * Math.Clamp(_loadingProgress, 0f, 1f));
            var fillRect = new SKRect(barX + 3f * d, barY + 3f * d, barX + fillW - 3f * d, barY + barH - 3f * d);
            if (fillRect.Width > fillRect.Height)
            {
                using var fillPaint = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(fillRect.Left, fillRect.Top),
                        new SKPoint(fillRect.Left, fillRect.Bottom),
                        new[]
                        {
                            new SKColor(0xFFFFE680),
                            new SKColor(0xFFF4B942),
                            new SKColor(0xFFC87A1E)
                        },
                        new[] { 0f, 0.5f, 1f },
                        SKShaderTileMode.Clamp)
                };
                canvas.DrawRoundRect(fillRect, fillRect.Height * 0.5f, fillRect.Height * 0.5f, fillPaint);
            }

            // Border for bar
            using (var borderPaint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 4f * d,
                Color = new SKColor(0xFFFFD86B),
                IsAntialias = true
            })
            {
                canvas.DrawRoundRect(innerBar, barH * 0.5f, barH * 0.5f, borderPaint);
            }

            // Percentage text
            int percent = (int)Math.Round(Math.Clamp(_loadingProgress, 0f, 1f) * 100f);
            using (var pctPaint = new SKPaint
            {
                Color = new SKColor(0xFFFFFFFF),
                TextSize = 20f * d,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            })
            {
                canvas.DrawText($"{percent}%", barX + barW * 0.5f, barY - 16f * d, pctPaint);
            }

            // Title & Tip
            using (var titlePaint = new SKPaint
            {
                Color = new SKColor(0xFFFFE680),
                TextSize = 24f * d,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            })
            {
                canvas.DrawText("Загрузка дачи...", width * 0.5f, barY - 74f * d, titlePaint);
            }

            using (var tipPaint = new SKPaint
            {
                Color = new SKColor(0xFFF8F1DE),
                TextSize = 16f * d,
                Typeface = _typefaceRegular,
                TextAlign = SKTextAlign.Left,
                IsAntialias = true
            })
            {
                string tip = _tips[_currentTipIndex % _tips.Length];
                DrawTextWrapped(canvas, tip, panel.Left + 20f * d, panel.Top + 24f * d, panel.Width - 40f * d, tipPaint, 21f * d);
            }
        }

        private void RenderGameplayBase(SKCanvas canvas, int width, int height)
        {
            if (_mapBitmap == null) return;

            // Фон вокруг карты (на случай портретного экрана)
            using (var bg = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0), new SKPoint(0, height),
                    new[] { new SKColor(0xFF6BB8E8), new SKColor(0xFF8ED26F) },
                    null,
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRect(0, 0, width, height, bg);
            }

            var mapRect = GetMapScreenRect();

            // Map
            using (var mapPaint = new SKPaint
            {
                IsAntialias = true,
                FilterQuality = SKFilterQuality.High
            })
            {
                canvas.DrawBitmap(_mapBitmap, new SKRect(0, 0, _mapBitmap.Width, _mapBitmap.Height), mapRect, mapPaint);
            }

            // 3D door openings
            for (int i = 0; i < _doors.Length; i++)
                DrawDoorOpening(canvas, _doors[i]);

            // Bed overlays
            DrawGardenOverlays(canvas);

            // Trees fruit indicator
            DrawTreesOverlay(canvas);

            // Bath trash badge
            DrawBathBadge(canvas);

            // Trash bin highlight
            DrawTrashBinOverlay(canvas);

            // Water source indicator
            DrawWaterOverlay(canvas);

            // Neighbor indicator
            DrawNeighborOverlay(canvas);

            // Tap ripple
            if (_tapRippleTimer > 0f)
            {
                var p = MapToScreen(_tapRippleRel.X, _tapRippleRel.Y);
                float r = (1f - _tapRippleTimer / 0.45f) * 38f * _density;
                using var ripplePaint = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 3f * _density,
                    Color = new SKColor(0xFFFFE680).WithAlpha((byte)(255f * (_tapRippleTimer / 0.45f))),
                    IsAntialias = true
                };
                canvas.DrawCircle(p.X, p.Y, r, ripplePaint);
            }

            // Characters
            if (_phase == GamePhase.IntroCutscene)
            {
                DrawCutsceneCharacters(canvas);
            }
            else
            {
                DrawPlayerCharacter(canvas);
            }
        }

        private void DrawDoorOpening(SKCanvas canvas, DoorOpening door)
        {
            if (_mapBitmap == null || door.Open < 0.01f)
                return;

            var rel = door.RelRect;
            var sLeftTop = MapToScreen(rel.Left, rel.Top);
            var sRightBot = MapToScreen(rel.Right, rel.Bottom);
            var destRect = new SKRect(sLeftTop.X, sLeftTop.Y, sRightBot.X, sRightBot.Y);

            if (destRect.Width <= 1 || destRect.Height <= 1)
                return;

            var srcRect = new SKRect(
                rel.Left * _mapBitmap.Width,
                rel.Top * _mapBitmap.Height,
                rel.Right * _mapBitmap.Width,
                rel.Bottom * _mapBitmap.Height);

            // Тёмный проём
            using (var dark = new SKPaint { Color = new SKColor(0xCC1C1410) })
            {
                canvas.DrawRoundRect(destRect, 4f * _density, 4f * _density, dark);
            }

            float angle = door.Open * 1.15f;
            float cosA = Math.Max(0.16f, (float)Math.Cos(angle));
            float sinA = (float)Math.Sin(angle);

            float hingeX = door.HingeOnLeft ? destRect.Left : destRect.Right;
            float hingeY = destRect.MidY;
            float skewFactor = -0.22f * sinA;

            var matrix = SKMatrix.CreateTranslation(-hingeX, -hingeY);
            matrix = matrix.PostConcat(SKMatrix.CreateScale(cosA, 1f));
            matrix = matrix.PostConcat(SKMatrix.CreateSkew(0f, skewFactor));
            matrix = matrix.PostConcat(SKMatrix.CreateTranslation(hingeX, hingeY));

            canvas.Save();
            canvas.SetMatrix(matrix);
            using (var paint = new SKPaint
            {
                IsAntialias = true,
                FilterQuality = SKFilterQuality.High
            })
            {
                canvas.DrawBitmap(_mapBitmap, srcRect, destRect, paint);
            }
            canvas.Restore();
        }

        private void DrawGardenOverlays(SKCanvas canvas)
        {
            for (int i = 0; i < _bedRects.Length && i < Save.Beds.Count; i++)
            {
                var bed = Save.Beds[i];
                if (bed.Stage == 0) continue;

                var r = _bedRects[i];
                var p1 = MapToScreen(r.Left, r.Top);
                var p2 = MapToScreen(r.Right, r.Bottom);
                var sr = new SKRect(p1.X, p1.Y, p2.X, p2.Y);

                // Подсветка грядки
                SKColor borderColor = bed.Stage == 3
                    ? new SKColor(0xFFFFD700)
                    : (bed.Stage == 1 ? new SKColor(0xFF7FD4FF) : new SKColor(0xFF9CE86B));

                using var border = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = (bed.Stage == 3 ? 4f : 2.5f) * _density,
                    Color = borderColor.WithAlpha(210),
                    IsAntialias = true
                };
                canvas.DrawRoundRect(sr, 6f * _density, 6f * _density, border);

                float mapWpx = _mapBitmap.Width * CurrentScale;
                var badgeCenter = new SKPoint(sr.MidX, sr.Top - 14f * _density);

                if (bed.Stage == 1)
                {
                    // Капля воды / росток
                    using var badgeBg = new SKPaint { Color = new SKColor(0xDD1F5D8A), IsAntialias = true };
                    canvas.DrawCircle(badgeCenter.X, badgeCenter.Y, 11f * _density, badgeBg);
                    using var txt = new SKPaint
                    {
                        Color = new SKColor(0xFFFFFFFF),
                        TextSize = 12f * _density,
                        Typeface = _typefaceBold,
                        TextAlign = SKTextAlign.Center,
                        IsAntialias = true
                    };
                    canvas.DrawText("💧", badgeCenter.X, badgeCenter.Y + 4f * _density, txt);
                }
                else if (bed.Stage == 2)
                {
                    float need = Save.HasWaterCan ? 7f : 12f;
                    float prog = Math.Clamp(bed.Timer / need, 0f, 1f);
                    var pbRect = new SKRect(sr.MidX - 18f * _density, sr.Top - 10f * _density, sr.MidX + 18f * _density, sr.Top - 4f * _density);
                    using var pbBg = new SKPaint { Color = new SKColor(0xCC222222), IsAntialias = true };
                    canvas.DrawRoundRect(pbRect, 3f * _density, 3f * _density, pbBg);
                    var fill = new SKRect(pbRect.Left + 1, pbRect.Top + 1, pbRect.Left + 1 + (pbRect.Width - 2) * prog, pbRect.Bottom - 1);
                    using var pbFill = new SKPaint { Color = new SKColor(0xFF7CE86B), IsAntialias = true };
                    canvas.DrawRoundRect(fill, 2f * _density, 2f * _density, pbFill);
                }
                else if (bed.Stage == 3)
                {
                    // Готово к сбору — золотой бейдж + спрайт овоща
                    using var glow = new SKPaint
                    {
                        Color = new SKColor(0xFFFFD700).WithAlpha(130),
                        IsAntialias = true
                    };
                    canvas.DrawCircle(badgeCenter.X, badgeCenter.Y, 16f * _density, glow);

                    int iconIdx = 27 + (i % 2); // 27 = pumpkin, 28 = carrots
                    if (iconIdx < _sprites.Length && _sprites[iconIdx] != null)
                    {
                        float s = 24f * _density;
                        var dest = new SKRect(badgeCenter.X - s * 0.5f, badgeCenter.Y - s * 0.5f, badgeCenter.X + s * 0.5f, badgeCenter.Y + s * 0.5f);
                        using var ip = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                        canvas.DrawBitmap(_sprites[iconIdx], new SKRect(0, 0, _sprites[iconIdx].Width, _sprites[iconIdx].Height), dest, ip);
                    }
                }
            }
        }

        private void DrawTreesOverlay(SKCanvas canvas)
        {
            if (Save.TreeFruitReady <= 0) return;

            var pos = MapToScreen(0.65f, 0.55f);
            float r = 18f * _density;

            using var bg = new SKPaint { Color = new SKColor(0xFFE53935), IsAntialias = true };
            canvas.DrawCircle(pos.X, pos.Y, r, bg);

            using var txt = new SKPaint
            {
                Color = SKColors.White,
                TextSize = 14f * _density,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            };
            canvas.DrawText($"{Save.TreeFruitReady}", pos.X, pos.Y + 5f * _density, txt);
        }

        private void DrawBathBadge(SKCanvas canvas)
        {
            if (Save.BathTrashCount <= 0) return;

            var pos = MapToScreen(0.55f, 0.12f);
            float r = 15f * _density;

            using var bg = new SKPaint { Color = new SKColor(0xFFD9534F), IsAntialias = true };
            canvas.DrawCircle(pos.X, pos.Y, r, bg);
            using var border = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2.5f * _density,
                Color = SKColors.White,
                IsAntialias = true
            };
            canvas.DrawCircle(pos.X, pos.Y, r, border);

            using var txt = new SKPaint
            {
                Color = SKColors.White,
                TextSize = 13f * _density,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            };
            canvas.DrawText($"{Save.BathTrashCount}", pos.X, pos.Y + 5f * _density, txt);
        }

        private void DrawTrashBinOverlay(SKCanvas canvas)
        {
            if (Save.CarriedTrash <= 0) return;

            var pos = MapToScreen(0.11f, 0.65f);
            float pulse = 1f + 0.15f * (float)Math.Sin(_phaseTimer * 6f);
            float r = 28f * _density * pulse;

            using var ring = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 4f * _density,
                Color = new SKColor(0xFFFFD700),
                IsAntialias = true
            };
            canvas.DrawCircle(pos.X, pos.Y, r, ring);
        }

        private void DrawWaterOverlay(SKCanvas canvas)
        {
            if (Save.HasWaterCan) return;
            var pos = MapToScreen(0.60f, 0.34f);
            using var bg = new SKPaint { Color = new SKColor(0xDD2196F3), IsAntialias = true };
            canvas.DrawCircle(pos.X, pos.Y, 13f * _density, bg);
            using var border = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2.5f * _density,
                Color = SKColors.White,
                IsAntialias = true
            };
            canvas.DrawCircle(pos.X, pos.Y, 13f * _density, border);
        }

        private void DrawNeighborOverlay(SKCanvas canvas)
        {
            var pos = MapToScreen(0.955f, 0.28f);
            using var bg = new SKPaint { Color = new SKColor(0xFFF4C430), IsAntialias = true };
            canvas.DrawCircle(pos.X, pos.Y, 13f * _density, bg);
            using var txt = new SKPaint
            {
                Color = new SKColor(0xFF4A2C0A),
                TextSize = 15f * _density,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            };
            canvas.DrawText("!", pos.X, pos.Y + 5f * _density, txt);
        }

        private void DrawCutsceneCharacters(SKCanvas canvas)
        {
            // Точки пути: верхняя левая калитка -> к дому/кострищу
            var path = new[]
            {
                new SKPoint(0.24f, 0.13f),
                new SKPoint(0.24f, 0.23f),
                new SKPoint(0.31f, 0.32f),
                new SKPoint(0.39f, 0.40f),
                new SKPoint(0.43f, 0.44f)
            };

            // Дедушка (2)
            {
                float t = Math.Clamp((_cutsceneTime - 0.1f) / 6.5f, 0f, 1f);
                var p = SamplePath(path, t * 0.9f);
                DrawMapCharacter(canvas, 2, p, 0.105f, false, (float)Math.Sin(_cutsceneTime * 10f));
            }

            // Бабушка (3)
            {
                float t = Math.Clamp((_cutsceneTime - 0.7f) / 6.8f, 0f, 1f);
                var p = SamplePath(path, t * 0.82f);
                DrawMapCharacter(canvas, 3, p, 0.10f, false, (float)Math.Sin(_cutsceneTime * 10f + 1f));
            }

            // Рыжий кот (8)
            {
                float t = Math.Clamp((_cutsceneTime - 0.3f) / 5.8f, 0f, 1f);
                var p = SamplePath(path, Math.Min(1f, t * 0.95f + 0.03f));
                p = new SKPoint(p.X + 0.025f, p.Y + 0.015f);
                DrawMapCharacter(canvas, 8, p, 0.07f, false, (float)Math.Abs(Math.Sin(_cutsceneTime * 12f)));
            }
        }

        private static SKPoint SamplePath(SKPoint[] points, float t)
        {
            if (points == null || points.Length == 0)
                return new SKPoint(0.5f, 0.5f);
            if (points.Length == 1)
                return points[0];

            t = Math.Clamp(t, 0f, 1f);
            float total = 0f;
            var lengths = new float[points.Length - 1];
            for (int i = 0; i < points.Length - 1; i++)
            {
                float dx = points[i + 1].X - points[i].X;
                float dy = points[i + 1].Y - points[i].Y;
                lengths[i] = (float)Math.Sqrt(dx * dx + dy * dy);
                total += lengths[i];
            }

            float target = total * t;
            float acc = 0f;
            for (int i = 0; i < lengths.Length; i++)
            {
                if (acc + lengths[i] >= target || i == lengths.Length - 1)
                {
                    float local = lengths[i] > 0.0001f ? (target - acc) / lengths[i] : 1f;
                    local = Math.Clamp(local, 0f, 1f);
                    return new SKPoint(
                        points[i].X + (points[i + 1].X - points[i].X) * local,
                        points[i].Y + (points[i + 1].Y - points[i].Y) * local);
                }
                acc += lengths[i];
            }
            return points[points.Length - 1];
        }

        private void DrawPlayerCharacter(SKCanvas canvas)
        {
            int spriteIdx = Save.AvatarType >= 0 ? Save.AvatarType : 8;
            float bob = (float)Math.Sin(_playerWalkPhase);
            DrawMapCharacter(canvas, spriteIdx, _playerRelPos, 0.10f, _playerFlip, Math.Abs(bob));
        }

        private void DrawMapCharacter(SKCanvas canvas, int spriteIdx, SKPoint relPos, float relScale, bool flip, float bob)
        {
            if (_mapBitmap == null) return;

            SKBitmap bmp = null;
            if (spriteIdx >= 0 && spriteIdx < _sprites.Length)
                bmp = _sprites[spriteIdx];

            if (bmp == null && spriteIdx == -1)
                bmp = _customAvatarBitmap;

            if (bmp == null) return;

            var p = MapToScreen(relPos.X, relPos.Y);
            float mapWpx = _mapBitmap.Width * CurrentScale;
            float targetH = Math.Max(20f, mapWpx * relScale);
            float aspect = bmp.Width / (float)Math.Max(1, bmp.Height);
            float targetW = targetH * aspect;

            // Тень
            using (var shadow = new SKPaint { Color = new SKColor(0x48000000), IsAntialias = true })
            {
                canvas.DrawOval(new SKRect(
                    p.X - targetW * 0.32f,
                    p.Y - targetH * 0.09f,
                    p.X + targetW * 0.32f,
                    p.Y + targetH * 0.09f), shadow);
            }

            float bobOffset = bob * targetH * 0.035f;
            var dest = new SKRect(
                p.X - targetW * 0.5f,
                p.Y - targetH + bobOffset,
                p.X + targetW * 0.5f,
                p.Y + bobOffset);

            canvas.Save();
            if (flip)
                canvas.Scale(-1f, 1f, p.X, p.Y);

            using var paint = new SKPaint
            {
                IsAntialias = true,
                FilterQuality = SKFilterQuality.High
            };
            canvas.DrawBitmap(bmp, new SKRect(0, 0, bmp.Width, bmp.Height), dest, paint);
            canvas.Restore();
        }

        private void RenderCutsceneOverlay(SKCanvas canvas, int width, int height)
        {
            float d = _density;

            // Верхнее затемнение
            using (var topShade = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0), new SKPoint(0, height * 0.18f),
                    new[] { new SKColor(0x88000000), new SKColor(0x00000000) },
                    null,
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRect(0, 0, width, height * 0.18f, topShade);
            }

            // Кнопка "Пропустить >>"
            float btnW = 150f * d;
            float btnH = 44f * d;
            _skipButtonRect = new SKRect(width - btnW - 16f * d, 16f * d, width - 16f * d, 16f * d + btnH);
            DrawPlayrixPanel(canvas, _skipButtonRect, 14f * d);

            using (var skipPaint = new SKPaint
            {
                Color = new SKColor(0xFFFFF5D6),
                TextSize = 16f * d,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            })
            {
                canvas.DrawText("Пропустить >>", _skipButtonRect.MidX, _skipButtonRect.MidY + 6f * d, skipPaint);
            }

            int lineIdx = GetCurrentCutsceneLineIndex();
            var line = _cutsceneLines[lineIdx];

            float boxH = Math.Max(170f * d, height * 0.26f);
            var boxRect = new SKRect(16f * d, height - boxH - 16f * d, width - 16f * d, height - 16f * d);
            DrawPlayrixPanel(canvas, boxRect, 20f * d);

            // Портрет
            float portSize = Math.Min(boxRect.Height - 32f * d, 108f * d);
            var portRect = new SKRect(
                boxRect.Left + 18f * d,
                boxRect.Top + (boxRect.Height - portSize) * 0.5f,
                boxRect.Left + 18f * d + portSize,
                boxRect.Top + (boxRect.Height - portSize) * 0.5f + portSize);

            DrawSpriteInCircle(canvas, line.SpriteIndex, portRect);

            // Имя и текст
            float textX = portRect.Right + 18f * d;
            float textMaxW = boxRect.Right - textX - 18f * d;

            using (var namePaint = new SKPaint
            {
                Color = new SKColor(0xFFFFE680),
                TextSize = 21f * d,
                Typeface = _typefaceBold,
                IsAntialias = true
            })
            {
                canvas.DrawText(line.Speaker, textX, boxRect.Top + 34f * d, namePaint);
            }

            using (var textPaint = new SKPaint
            {
                Color = new SKColor(0xFFFDF6E4),
                TextSize = 17f * d,
                Typeface = _typefaceRegular,
                IsAntialias = true
            })
            {
                DrawTextWrapped(canvas, line.Text, textX, boxRect.Top + 64f * d, textMaxW, textPaint, 23f * d);
            }

            using (var hintPaint = new SKPaint
            {
                Color = new SKColor(0xFFEEDC9A),
                TextSize = 13f * d,
                Typeface = _typefaceRegular,
                TextAlign = SKTextAlign.Right,
                IsAntialias = true
            })
            {
                canvas.DrawText("Нажмите, чтобы продолжить ▶", boxRect.Right - 16f * d, boxRect.Bottom - 12f * d, hintPaint);
            }
        }

        private void RenderGameplayHud(SKCanvas canvas, int width, int height)
        {
            float d = _density;

            // Верхняя левая кнопка профиля
            var profileRect = new SKRect(12f * d, 12f * d, 240f * d, 74f * d);
            DrawPlayrixPanel(canvas, profileRect, 18f * d);

            var avatarRect = new SKRect(profileRect.Left + 7f * d, profileRect.Top + 7f * d, profileRect.Left + 55f * d, profileRect.Bottom - 7f * d);
            DrawRoundAvatar(canvas, avatarRect);

            using (var nickPaint = new SKPaint
            {
                Color = new SKColor(0xFFFFF5D6),
                TextSize = 15f * d,
                Typeface = _typefaceBold,
                IsAntialias = true
            })
            {
                string nick = Save.Nickname ?? "Дачник";
                if (nick.Length > 13) nick = nick.Substring(0, 12) + "…";
                canvas.DrawText(nick, avatarRect.Right + 8f * d, profileRect.MidY - 2f * d, nickPaint);
            }

            using (var subPaint = new SKPaint
            {
                Color = new SKColor(0xFFE6D4A8),
                TextSize = 11f * d,
                Typeface = _typefaceRegular,
                IsAntialias = true
            })
            {
                canvas.DrawText("Профиль", avatarRect.Right + 8f * d, profileRect.MidY + 14f * d, subPaint);
            }

            // Верхний правый HUD: монеты, силы, хлам
            float statW = 152f * d;
            float statH = 42f * d;
            float sx = width - statW - 12f * d;
            float sy = 12f * d;

            // Монеты
            var coinsRect = new SKRect(sx, sy, sx + statW, sy + statH);
            DrawPlayrixPanel(canvas, coinsRect, 14f * d, new SKColor(0xFF9B6B2E), new SKColor(0xFF6B461A));
            using (var tp = new SKPaint
            {
                Color = new SKColor(0xFFFFE680),
                TextSize = 16f * d,
                Typeface = _typefaceBold,
                IsAntialias = true
            })
            {
                canvas.DrawText($"💰 {Save.Coins}", coinsRect.Left + 12f * d, coinsRect.MidY + 6f * d, tp);
            }

            // Силы
            sy += statH + 8f * d;
            var energyRect = new SKRect(sx, sy, sx + statW, sy + statH);
            DrawPlayrixPanel(canvas, energyRect, 14f * d, new SKColor(0xFF4E8F3A), new SKColor(0xFF2F5E21));
            using (var tp = new SKPaint
            {
                Color = new SKColor(0xFFF2FFE6),
                TextSize = 16f * d,
                Typeface = _typefaceBold,
                IsAntialias = true
            })
            {
                canvas.DrawText($"⚡ {Save.Energy}/100", energyRect.Left + 12f * d, energyRect.MidY + 6f * d, tp);
            }

            // Статус переноски хлама
            if (Save.CarriedTrash > 0)
            {
                sy += statH + 8f * d;
                var trashRect = new SKRect(sx, sy, sx + statW, sy + statH);
                DrawPlayrixPanel(canvas, trashRect, 14f * d, new SKColor(0xFFD9534F), new SKColor(0xFF9C2B27));
                using var tp = new SKPaint
                {
                    Color = SKColors.White,
                    TextSize = 14f * d,
                    Typeface = _typefaceBold,
                    IsAntialias = true
                };
                canvas.DrawText("🗑 В руках: хлам!", trashRect.Left + 10f * d, trashRect.MidY + 5f * d, tp);
            }

            // Нижняя панель подсказки-задачи
            string task = GetCurrentTaskHint();
            var taskRect = new SKRect(16f * d, height - 52f * d, width - 16f * d, height - 12f * d);
            DrawPlayrixPanel(canvas, taskRect, 14f * d, new SKColor(0xE65A3B1E), new SKColor(0xE63E2611));
            using (var tp = new SKPaint
            {
                Color = new SKColor(0xFFFFF5D6),
                TextSize = 14f * d,
                Typeface = _typefaceRegular,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            })
            {
                canvas.DrawText(task, taskRect.MidX, taskRect.MidY + 5f * d, tp);
            }
        }

        private string GetCurrentTaskHint()
        {
            if (Save.BathTrashCount > 0 && Save.CarriedTrash == 0)
                return "Задача: возьмите хлам в бане (сверху в центре) и отнесите в зелёный контейнер слева внизу";
            if (Save.CarriedTrash > 0)
                return "Задача: отнесите хлам в зелёный контейнер у нижних ворот";
            if (Save.BathTrashCount == 0)
            {
                bool allEmpty = true;
                bool anyReady = false;
                foreach (var b in Save.Beds)
                {
                    if (b.Stage != 0) allEmpty = false;
                    if (b.Stage == 3) anyReady = true;
                }
                if (allEmpty) return "Задача: посадите овощи на 6 грядках справа (нажмите на грядку)";
                if (anyReady) return "Задача: соберите созревший урожай с грядок и фрукты с деревьев!";
                return "Задача: поливайте грядки, собирайте урожай, навестите соседа или испеките пирог в доме";
            }
            return "Нажмите на объект на карте";
        }

        private void RenderModal(SKCanvas canvas, int width, int height)
        {
            if (!_modalVisible) return;

            float d = _density;

            using (var dim = new SKPaint { Color = new SKColor(0x88000000) })
            {
                canvas.DrawRect(0, 0, width, height, dim);
            }

            float panelW = Math.Min(width - 32f * d, 420f * d);
            float btnCount = _modalButtons.Count;
            float panelH = (176f * d) + btnCount * 54f * d;
            var rect = new SKRect(
                width * 0.5f - panelW * 0.5f,
                height * 0.5f - panelH * 0.5f,
                width * 0.5f + panelW * 0.5f,
                height * 0.5f + panelH * 0.5f);

            DrawPlayrixPanel(canvas, rect, 22f * d);

            using (var titlePaint = new SKPaint
            {
                Color = new SKColor(0xFFFFE680),
                TextSize = 22f * d,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            })
            {
                canvas.DrawText(_modalTitle, rect.MidX, rect.Top + 36f * d, titlePaint);
            }

            using (var textPaint = new SKPaint
            {
                Color = new SKColor(0xFFFDF6E4),
                TextSize = 16f * d,
                Typeface = _typefaceRegular,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            })
            {
                DrawTextWrapped(canvas, _modalText, rect.Left + 24f * d, rect.Top + 68f * d, rect.Width - 48f * d, textPaint, 22f * d);
            }

            _modalButtonRects.Clear();
            float btnW = rect.Width - 48f * d;
            float btnH = 42f * d;
            float by = rect.Bottom - 24f * d - btnCount * (btnH + 8f * d);

            for (int i = 0; i < _modalButtons.Count; i++)
            {
                var btn = _modalButtons[i];
                var br = new SKRect(rect.Left + 24f * d, by, rect.Left + 24f * d + btnW, by + btnH);
                DrawPlayrixPanel(canvas, br, 14f * d, new SKColor(0xFFD89638), new SKColor(0xFF9D6317));

                using (var bp = new SKPaint
                {
                    Color = new SKColor(0xFF2D1A0A),
                    TextSize = 15f * d,
                    Typeface = _typefaceBold,
                    TextAlign = SKTextAlign.Center,
                    IsAntialias = true
                })
                {
                    canvas.DrawText(btn.Label, br.MidX, br.MidY + 5f * d, bp);
                }

                var captured = btn.OnClick;
                _modalButtonRects.Add((br, captured));
                by += btnH + 8f * d;
            }
        }

        private void RenderToast(SKCanvas canvas, int width, int height)
        {
            if (_toastTimer <= 0f || string.IsNullOrEmpty(_toastText))
                return;

            float d = _density;
            float alpha = Math.Clamp(_toastTimer / 0.6f, 0f, 1f);
            byte a = (byte)(alpha * 230f);

            using var tpMeasure = new SKPaint
            {
                TextSize = 14f * d,
                Typeface = _typefaceBold
            };
            float tw = tpMeasure.MeasureText(_toastText);
            float boxW = Math.Min(width - 24f * d, tw + 36f * d);
            float boxH = 40f * d;
            var rect = new SKRect(width * 0.5f - boxW * 0.5f, 96f * d, width * 0.5f + boxW * 0.5f, 96f * d + boxH);

            using var bg = new SKPaint
            {
                Color = new SKColor(0xDD2B1A0D).WithAlpha(a),
                IsAntialias = true
            };
            canvas.DrawRoundRect(rect, 12f * d, 12f * d, bg);

            using var border = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2f * d,
                Color = new SKColor(0xFFFFD86B).WithAlpha(a),
                IsAntialias = true
            };
            canvas.DrawRoundRect(rect, 12f * d, 12f * d, border);

            using var textPaint = new SKPaint
            {
                Color = new SKColor(0xFFFFF5D6).WithAlpha(a),
                TextSize = 14f * d,
                Typeface = _typefaceBold,
                TextAlign = SKTextAlign.Center,
                IsAntialias = true
            };
            canvas.DrawText(_toastText, rect.MidX, rect.MidY + 5f * d, textPaint);
        }

        // ---------- DRAW HELPERS ----------

        private void DrawPlayrixPanel(
            SKCanvas canvas,
            SKRect rect,
            float radius,
            SKColor? topColor = null,
            SKColor? bottomColor = null)
        {
            var c1 = topColor ?? new SKColor(0xFFA97132);
            var c2 = bottomColor ?? new SKColor(0xFF6B4216);

            using (var shadow = new SKPaint
            {
                Color = new SKColor(0x55000000),
                IsAntialias = true
            })
            {
                var sRect = new SKRect(rect.Left + 2f * _density, rect.Top + 4f * _density, rect.Right + 2f * _density, rect.Bottom + 4f * _density);
                canvas.DrawRoundRect(sRect, radius, radius, shadow);
            }

            using (var fill = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(rect.Left, rect.Top),
                    new SKPoint(rect.Left, rect.Bottom),
                    new[] { c1, c2 },
                    null,
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRoundRect(rect, radius, radius, fill);
            }

            using (var outer = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 3.5f * _density,
                Color = new SKColor(0xFFFFD86B),
                IsAntialias = true
            })
            {
                canvas.DrawRoundRect(rect, radius, radius, outer);
            }

            var innerRect = new SKRect(rect.Left + 3f * _density, rect.Top + 3f * _density, rect.Right - 3f * _density, rect.Bottom - 3f * _density);
            using (var inner = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.5f * _density,
                Color = new SKColor(0x66FFF5C2),
                IsAntialias = true
            })
            {
                canvas.DrawRoundRect(innerRect, Math.Max(1f, radius - 3f * _density), Math.Max(1f, radius - 3f * _density), inner);
            }
        }

        private void DrawRoundAvatar(SKCanvas canvas, SKRect dest)
        {
            float radius = Math.Min(dest.Width, dest.Height) * 0.5f;
            canvas.Save();

            using (var path = new SKPath())
            {
                path.AddCircle(dest.MidX, dest.MidY, radius);
                canvas.ClipPath(path, SKClipOperation.Intersect, true);
            }

            using (var bg = new SKPaint { Color = new SKColor(0xFFF6E7C8) })
            {
                canvas.DrawRect(dest, bg);
            }

            SKBitmap bmp = null;
            if (Save.AvatarType == -1 && _customAvatarBitmap != null)
            {
                bmp = _customAvatarBitmap;
            }
            else
            {
                int idx = Save.AvatarType;
                if (idx < 0 || idx >= _sprites.Length || _sprites[idx] == null)
                    idx = 8;
                bmp = _sprites[idx];
            }

            if (bmp != null)
            {
                float bw = bmp.Width;
                float bh = bmp.Height;
                float scale = Math.Max(dest.Width / bw, dest.Height / bh);
                float dw = bw * scale;
                float dh = bh * scale;
                var fitRect = new SKRect(
                    dest.MidX - dw * 0.5f,
                    dest.MidY - dh * 0.5f,
                    dest.MidX + dw * 0.5f,
                    dest.MidY + dh * 0.5f);

                using var paint = new SKPaint
                {
                    IsAntialias = true,
                    FilterQuality = SKFilterQuality.High
                };
                canvas.DrawBitmap(bmp, new SKRect(0, 0, bmp.Width, bmp.Height), fitRect, paint);
            }

            canvas.Restore();

            using var ring = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 3.5f * _density,
                Color = new SKColor(0xFFFFD86B),
                IsAntialias = true
            };
            canvas.DrawCircle(dest.MidX, dest.MidY, radius - 1.5f * _density, ring);
        }

        private void DrawSpriteInCircle(SKCanvas canvas, int spriteIdx, SKRect dest)
        {
            float radius = Math.Min(dest.Width, dest.Height) * 0.5f;
            canvas.Save();
            using (var path = new SKPath())
            {
                path.AddCircle(dest.MidX, dest.MidY, radius);
                canvas.ClipPath(path, SKClipOperation.Intersect, true);
            }

            using (var bg = new SKPaint { Color = new SKColor(0xFFF6E7C8) })
            {
                canvas.DrawRect(dest, bg);
            }

            SKBitmap bmp = null;
            if (spriteIdx >= 0 && spriteIdx < _sprites.Length)
                bmp = _sprites[spriteIdx];
            if (bmp == null && spriteIdx == -1)
                bmp = _customAvatarBitmap;

            if (bmp != null)
            {
                float bw = bmp.Width;
                float bh = bmp.Height;
                float scale = Math.Max(dest.Width / bw, dest.Height / bh);
                float dw = bw * scale;
                float dh = bh * scale;
                var fitRect = new SKRect(
                    dest.MidX - dw * 0.5f,
                    dest.MidY - dh * 0.5f,
                    dest.MidX + dw * 0.5f,
                    dest.MidY + dh * 0.5f);

                using var paint = new SKPaint
                {
                    IsAntialias = true,
                    FilterQuality = SKFilterQuality.High
                };
                canvas.DrawBitmap(bmp, new SKRect(0, 0, bmp.Width, bmp.Height), fitRect, paint);
            }
            canvas.Restore();

            using var ring = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 3.5f * _density,
                Color = new SKColor(0xFFFFD86B),
                IsAntialias = true
            };
            canvas.DrawCircle(dest.MidX, dest.MidY, radius - 1.5f * _density, ring);
        }

        private static void DrawCenterCropBitmap(SKCanvas canvas, SKBitmap bmp, SKRect dest)
        {
            if (bmp == null) return;

            float bw = bmp.Width;
            float bh = bmp.Height;
            float destAspect = dest.Width / Math.Max(1f, dest.Height);
            float srcAspect = bw / Math.Max(1f, bh);

            SKRect src;
            if (srcAspect > destAspect)
            {
                float cropW = bh * destAspect;
                float left = (bw - cropW) * 0.5f;
                src = new SKRect(left, 0, left + cropW, bh);
            }
            else
            {
                float cropH = bw / destAspect;
                float top = (bh - cropH) * 0.5f;
                src = new SKRect(0, top, bw, top + cropH);
            }

            using var paint = new SKPaint
            {
                IsAntialias = true,
                FilterQuality = SKFilterQuality.High
            };
            canvas.DrawBitmap(bmp, src, dest, paint);
        }

        private void DrawTextWrapped(SKCanvas canvas, string text, float x, float y, float maxWidth, SKPaint paint, float lineHeight)
        {
            if (string.IsNullOrEmpty(text) || paint == null) return;

            var words = text.Split(' ');
            string line = "";
            float curY = y;

            foreach (var word in words)
            {
                string test = string.IsNullOrEmpty(line) ? word : line + " " + word;
                if (paint.MeasureText(test) > maxWidth && !string.IsNullOrEmpty(line))
                {
                    canvas.DrawText(line, x, curY, paint);
                    curY += lineHeight;
                    line = word;
                }
                else
                {
                    line = test;
                }
            }

            if (!string.IsNullOrEmpty(line))
                canvas.DrawText(line, x, curY, paint);
        }
    }
}
