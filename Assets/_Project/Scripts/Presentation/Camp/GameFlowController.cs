using System.Collections.Generic;
using Grimhand.Content;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Persistence;
using Grimhand.Presentation.Audio;
using Grimhand.Presentation.Battle;
using Grimhand.Steam;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Grimhand.Presentation.Camp
{
    /// <summary>主菜单 ↔ 营地 ↔ 战斗/远征 流程切换。</summary>
    [DisallowMultipleComponent]
    public sealed class GameFlowController : MonoBehaviour
    {
        [SerializeField] BattleScreenController battleController;
        [SerializeField] GameMenuView gameMenu;
        [SerializeField] ExpeditionEscMenuView escMenu;
        [SerializeField] GameSettingsOverlayView settingsOverlay;
        [SerializeField] CampScreenView campScreen;
        [SerializeField] ChampionCampOverlayView championCamp;
        [SerializeField] TalentCampOverlayView talentCamp;
        [SerializeField] PortalOverlayView portalOverlay;
        [SerializeField] MetaShopOverlayView metaShop;
        [SerializeField] LibraryCodexOverlayView libraryCodex;
        [SerializeField] BattleSetupSO battleSetup;
        [SerializeField] ExpeditionSetupSO expeditionSetup;

        CampRosterState _roster;
        CampMetaState _meta;
        CampCollectionState _collection;
        PlayerProfileState _profile;
        SaveService _saveService;
        SteamAchievementSync _achievementSync;
        Dictionary<string, CardDefinitionSO> _definitions;

        bool _trackingExpedition;
        bool _trackingTrainingGround;
        bool _runEndHandled;
        bool _completedTutorialThisReturn;
        ExpeditionPhase? _lastCheckpointPhase;
        int _activeMapStartLayer = 1;
        CampConfirmPromptView _campReturnConfirm;

        void Awake()
        {
            Grimhand.Battle.BattleEngine.ErrorSink = Debug.LogException;
            EnsureReferences();
        }

        void Start()
        {
            EnsureReferences();
            InitializeAudio();
            GameSettings.ApplyAudioVolumes();
            GameSettings.ApplyDisplaySettings();

            if (battleController == null)
            {
                Debug.LogError("[GameFlow] 未绑定 BattleScreenController。");
                return;
            }

            if (battleSetup == null)
                battleSetup = battleController.BattleSetup;
            if (expeditionSetup == null)
                expeditionSetup = battleController.ExpeditionSetup;

            _definitions = CardVisualResolver.BuildDefinitionLookup(battleSetup, expeditionSetup);
            var validationContext = SaveValidationContextBuilder.Build(expeditionSetup);

            SteamCloudProfileSync.EnsureInitialized();
            LocalFileSaveStorage.MigrateFromLegacyPersistentPathIfNeeded(SaveService.DefaultSaveDirectory);
            var localStorage = new LocalFileSaveStorage(SaveService.DefaultSaveDirectory);
            var pull = SteamCloudProfileSync.PullIfCloudNewer(localStorage,validationContext);
            if (pull.Result == SteamCloudSyncResult.Kind.Failed)
                Debug.LogWarning($"[GameFlow] Steam Cloud pull: {pull.Message}");
            else if (pull.Result != SteamCloudSyncResult.Kind.Skipped)
                Debug.Log($"[GameFlow] Steam Cloud pull: {pull.Result} ({pull.Message})");

            _saveService = new SaveService(localStorage, validationContext);

            var loadResult = _saveService.LoadOrCreate(() =>
                PlayerProfileFactory.CreateNew(battleSetup, expeditionSetup));
            _profile = loadResult.Profile;
            _meta = _profile.Meta;
            _roster = _profile.Roster;
            _collection = _profile.Collection;
            _achievementSync = GetComponent<SteamAchievementSync>() ?? gameObject.AddComponent<SteamAchievementSync>();
            ReconcileAchievements();
            _achievementSync.Bind(_profile);

            Debug.Log(
                $"[GameFlow] 存档目录: {SaveService.DefaultSaveDirectory} | " +
                $"来源={loadResult.Source} | 教程已完成={_profile.HasCompletedTutorial}");

            if (loadResult.Source != SaveLoadSource.Primary)
                Debug.Log($"[GameFlow] 读档: {loadResult.Message} ({loadResult.Source})");

            var cardPrefab = battleController.HandCardPrefab;
            var cardCatalog = battleController.CardVisualCatalog;
            var charCatalog = battleController.CharacterVisualCatalog;
            var uiIcons = battleController.UiIconCatalog;
            var relicCatalog = battleController.RelicVisualCatalog;

            gameMenu?.ConfigureArt(uiIcons);
            escMenu?.ConfigureArt(uiIcons);
            gameMenu?.Initialize(
                EnterCampFromMenu,
                AbandonActiveRunAndEnterCamp,
                ContinueExpedition,
                OpenSettings,
                QuitGame,
                uiIcons);
            escMenu?.Initialize(
                CloseEscMenu,
                OpenSettings,
                ForfeitExpeditionFromEsc,
                QuitGame,
                uiIcons);
            settingsOverlay?.ConfigureArt(uiIcons);
            settingsOverlay?.Initialize(CloseSettings, uiIcons);
            battleController?.BindBattleHudSettings(HandleEscapePressed);

            campScreen?.ConfigureArt(uiIcons);
            campScreen?.Initialize(
                OpenChampionCamp,
                OpenPortal,
                OpenTalentCamp,
                OpenMetaShop,
                OpenTrainingGround,
                uiIcons,
                ShowComingSoon,
                OpenLibrary,
                OpenSettings,
                OpenCollection);
            championCamp?.Initialize(
                battleSetup,
                expeditionSetup,
                cardPrefab,
                cardCatalog,
                charCatalog,
                uiIcons,
                _definitions,
                OnRosterSaved,
                OnCollectionSaved,
                OnAccountGoldChanged,
                OnOverlayClosed);
            talentCamp?.Initialize(
                battleSetup,
                charCatalog,
                uiIcons,
                OnMetaSaved,
                OnOverlayClosed);
            portalOverlay?.Initialize(
                charCatalog, uiIcons, cardPrefab, cardCatalog, _definitions, BeginExpedition, OnOverlayClosed,
                OnMetaSaved);
            metaShop?.Initialize(
                expeditionSetup,
                battleSetup,
                cardPrefab,
                cardCatalog,
                charCatalog,
                uiIcons,
                _definitions,
                OnShopProfileChanged,
                OnOverlayClosed);
            libraryCodex?.Initialize(
                cardPrefab,
                cardCatalog,
                charCatalog,
                relicCatalog,
                uiIcons,
                _definitions,
                OnOverlayClosed);

            battleController.SetCampRoster(_roster);
            battleController.SetCampMeta(_meta);
            battleController.PrepareSession(startExpedition: false);
            battleController.Session.Changed += OnSessionChanged;
            battleController.Session.ReturnToCampRequested = ReturnToCampFromRunEnd;

            ShowMainMenu();
        }

        void OnDestroy()
        {
            if (battleController?.Session != null)
                battleController.Session.Changed -= OnSessionChanged;
        }

        void ShowMainMenu()
        {
            _campReturnConfirm?.Hide();
            campScreen?.Hide();
            championCamp?.Hide();
            talentCamp?.Hide();
            portalOverlay?.Hide();
            metaShop?.Hide();
            libraryCodex?.Hide();
            settingsOverlay?.Hide();
            battleController.SetBattleScreenVisible(false);
            GameAudioService.Instance.PlayCampBgm();
            escMenu?.Hide();
            gameMenu?.Show(_profile.HasActiveRun);
        }

        void EnterCampFromMenu()
        {
            if (_profile != null && !_profile.HasCompletedTutorial)
            {
                BeginTutorialExpedition();
                return;
            }

            gameMenu?.Hide();
            escMenu?.Hide();
            ShowCamp();
        }

        void AbandonActiveRunAndEnterCamp()
        {
            if (_profile != null && _profile.HasActiveRun)
            {
                var mapStart = _profile.ActiveRun.MapStartLayer > 0
                    ? _profile.ActiveRun.MapStartLayer
                    : 1;
                var config = battleController?.Session?.BuildExpeditionConfig(mapStart);
                ActiveRunPersistence.TryAbandonAndSettle(_profile, _meta, config);
                SaveProfile();
            }

            _trackingExpedition = false;
            _runEndHandled = false;
            _lastCheckpointPhase = null;
            battleController?.ClearExpeditionAfterLeave();
            gameMenu?.Hide();

            if (_profile != null && !_profile.HasCompletedTutorial)
            {
                BeginTutorialExpedition();
                return;
            }

            ShowCamp();
            campScreen?.RefreshAccountGold(_profile.AccountGold);
            campScreen?.ShowToast("已放弃上次远征并完成结算。");
        }

        void ShowCamp()
        {
            escMenu?.Hide();
            campScreen?.Show(_profile.AccountGold);
            RefreshCampHeroes();
            championCamp?.Hide();
            talentCamp?.Hide();
            portalOverlay?.Hide();
            metaShop?.Hide();
            libraryCodex?.Hide();
            settingsOverlay?.Hide();
            battleController.SetBattleScreenVisible(false);
            GameAudioService.Instance.PlayCampBgm();
        }

        void ReturnToCampFromRunEnd()
        {
            var wasTraining = _trackingTrainingGround;
            var wasTutorialComplete = _completedTutorialThisReturn;
            _completedTutorialThisReturn = false;
            _trackingExpedition = false;
            _trackingTrainingGround = false;
            escMenu?.Hide();
            battleController?.ClearExpeditionAfterLeave();
            battleController.SetBattleScreenVisible(false);
            ShowCamp();
            campScreen?.RefreshAccountGold(_profile.AccountGold);
            if (wasTraining)
                campScreen?.ShowToast("已返回营地。");
            else if (wasTutorialComplete)
                campScreen?.ShowToast("教程完成。可以在军营调整编队，再从传送门出发。");
        }

        void ShowBattle()
        {
            gameMenu?.Hide();
            escMenu?.Hide();
            campScreen?.Hide();
            championCamp?.Hide();
            talentCamp?.Hide();
            portalOverlay?.Hide();
            metaShop?.Hide();
            libraryCodex?.Hide();
            settingsOverlay?.Hide();
            battleController.SetBattleScreenVisible(true);
        }

        void OpenSettings()
        {
            if (settingsOverlay == null)
            {
                Debug.LogWarning("[GameFlow] Settings overlay missing。");
                return;
            }

            settingsOverlay.Show();
        }

        void CloseSettings()
        {
            // 从 ESC 菜单打开的设置：关掉设置后留在 ESC 菜单，不要跳到主菜单
            if (escMenu != null && escMenu.IsOpen)
                return;

            if (campScreen != null && campScreen.gameObject.activeSelf)
                return;

            // 战斗中（含 ESC 遮罩下）一律不弹主菜单
            if (_trackingExpedition || _trackingTrainingGround || IsBattleUiVisible())
                return;

            gameMenu?.Show(_profile.HasActiveRun);
        }

        void CloseEscMenu()
        {
            // 先确保战斗屏激活（开 ESC 曾误关根节点时的兜底），再恢复 HUD
            battleController?.SetBattleScreenVisible(true);
            FindAnyObjectByType<BattleScreenView>(FindObjectsInactive.Include)?.SetEscUiSuppressed(false);
            escMenu?.Hide();
        }

        void ForfeitExpeditionFromEsc()
        {
            settingsOverlay?.Hide();
            escMenu?.Hide();

            if (_trackingTrainingGround)
            {
                _trackingTrainingGround = false;
                _trackingExpedition = false;
                _runEndHandled = true;
                _lastCheckpointPhase = null;
                battleController?.ClearExpeditionAfterLeave();
                battleController.SetBattleScreenVisible(false);
                ShowCamp();
                campScreen?.ShowToast("已离开训练场。");
                return;
            }

            // 有进行中的远征：进入结算面板展示本局经验/金币，点返回营地再回营
            if (_trackingExpedition && battleController?.Session?.Expedition != null)
            {
                battleController.SetBattleScreenVisible(true);
                FindAnyObjectByType<BattleScreenView>(FindObjectsInactive.Include)?.SetEscUiSuppressed(false);
                battleController.Session.AbandonExpeditionRun("已放弃远征。");
                return;
            }

            if (_profile != null && _profile.HasActiveRun)
            {
                var mapStart = _profile.ActiveRun.MapStartLayer > 0
                    ? _profile.ActiveRun.MapStartLayer
                    : 1;
                var config = battleController?.Session?.BuildExpeditionConfig(mapStart);
                ActiveRunPersistence.TryAbandonAndSettle(_profile, _meta, config);
                SaveProfile();
            }

            _trackingExpedition = false;
            _runEndHandled = true;
            _lastCheckpointPhase = null;
            battleController?.ClearExpeditionAfterLeave();
            battleController.SetBattleScreenVisible(false);
            ShowCamp();
            campScreen?.RefreshAccountGold(_profile.AccountGold);
            campScreen?.ShowToast("已放弃远征并完成结算。");
        }

        void QuitGame()
        {
            SaveProfile();
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                HandleEscapePressed();
                return;
            }

            if (!CanUseExpeditionHotkeys())
                return;

            if (keyboard.tabKey.wasPressedThisFrame)
                battleController?.ToggleInventoryHotkey();
            else if (keyboard.mKey.wasPressedThisFrame)
                battleController?.ToggleMapHotkey();
            else if (keyboard.nKey.wasPressedThisFrame)
                battleController?.ToggleTurnDetailHotkey();
        }

        bool CanUseExpeditionHotkeys()
        {
            if (!(_trackingExpedition || _trackingTrainingGround))
                return false;
            if (!IsBattleUiVisible())
                return false;
            if (settingsOverlay != null && settingsOverlay.IsOpen)
                return false;
            if (escMenu != null && escMenu.IsOpen)
                return false;
            if (TryCancelOpenConfirmPromptsExists())
                return false;
            return true;
        }

        // 仅探测是否有打开的确认框（不执行取消）
        bool TryCancelOpenConfirmPromptsExists() =>
            (gameMenu != null && gameMenu.IsAbandonConfirmOpen)
            || (escMenu != null && escMenu.IsForfeitConfirmOpen)
            || (_campReturnConfirm != null && _campReturnConfirm.IsOpen);

        void HandleEscapePressed()
        {
            // 1) 是/否确认框：ESC = 否
            if (TryCancelOpenConfirmPrompts())
                return;

            // 2) 设置页
            if (settingsOverlay != null && settingsOverlay.IsOpen)
            {
                settingsOverlay.Hide();
                return;
            }

            // 3) ESC 菜单本身
            if (escMenu != null && escMenu.IsOpen)
            {
                CloseEscMenu();
                return;
            }

            // 4) 局内浮层（背包/地图/图鉴等）逐级关闭
            if (IsBattleUiVisible() && battleController != null && battleController.TryHandleEscapeOverlays())
                return;

            // 5) 局外营地多层界面逐级返回
            if (TryHandleCampOverlayEscape())
                return;

            // 6) 营地主界面：确认是否返回主菜单
            if (IsCampRootVisible())
            {
                ShowCampReturnToMenuConfirm();
                return;
            }

            // 7) 远征/训练场：打开 ESC 菜单
            if (!CanOpenEscMenu())
                return;

            OpenEscMenu();
        }

        bool IsCampRootVisible() =>
            campScreen != null
            && campScreen.gameObject.activeInHierarchy
            && !IsBattleUiVisible()
            && (gameMenu == null || !gameMenu.IsOpen);

        bool TryCancelOpenConfirmPrompts()
        {
            if (gameMenu != null && gameMenu.IsAbandonConfirmOpen && gameMenu.TryHandleEscape())
                return true;

            if (escMenu != null && escMenu.IsForfeitConfirmOpen)
            {
                escMenu.HideForfeitConfirm();
                return true;
            }

            if (_campReturnConfirm != null && _campReturnConfirm.TryCancelViaEscape())
                return true;

            return false;
        }

        void ShowCampReturnToMenuConfirm()
        {
            EnsureCampReturnConfirm();
            if (_campReturnConfirm == null)
            {
                ShowMainMenu();
                return;
            }

            if (_campReturnConfirm.IsOpen)
                return;

            _campReturnConfirm.Show(
                "返回主菜单",
                "确定要返回主菜单吗？",
                "取消",
                "确认",
                onCancel: null,
                onConfirm: ShowMainMenu);
        }

        void EnsureCampReturnConfirm()
        {
            if (_campReturnConfirm != null)
                return;

            var parent = campScreen != null ? campScreen.transform : transform;
            var uiIcons = battleController != null ? battleController.UiIconCatalog : null;
            _campReturnConfirm = CampConfirmPromptView.Create(parent, uiIcons, "CampReturnConfirm");
            _campReturnConfirm.Hide();
        }

        bool TryHandleCampOverlayEscape()
        {
            if (championCamp != null && championCamp.IsOpen)
                return championCamp.TryHandleEscape();

            if (talentCamp != null && talentCamp.IsOpen)
                return talentCamp.TryHandleEscape();

            if (portalOverlay != null && portalOverlay.IsOpen)
                return portalOverlay.TryHandleEscape();

            if (metaShop != null && metaShop.IsOpen)
                return metaShop.TryHandleEscape();

            if (libraryCodex != null && libraryCodex.IsOpen)
                return libraryCodex.TryHandleEscape();

            return false;
        }

        bool CanOpenEscMenu() =>
            (_trackingExpedition || _trackingTrainingGround)
            && battleController != null
            && IsBattleUiVisible();

        bool IsBattleUiVisible()
        {
            var screen = FindAnyObjectByType<BattleScreenView>(FindObjectsInactive.Include);
            return screen != null && screen.gameObject.activeInHierarchy;
        }

        void OpenEscMenu()
        {
            EnsureReferences();
            if (escMenu == null)
            {
                Debug.LogWarning("[GameFlow] Esc menu missing。");
                return;
            }

            var uiIcons = battleController?.UiIconCatalog;
            Sprite bg;
            if (_trackingTrainingGround)
            {
                bg = uiIcons?.TrainingGroundBackground ?? uiIcons?.CaveBackground;
            }
            else
            {
                var layer = ExpeditionPathArt.ResolvePresentationLayer(battleController?.Session?.Expedition?.Run);
                bg = ExpeditionPathArt.ResolveRouteSelectBackground(uiIcons, layer);
            }

            FindAnyObjectByType<BattleScreenView>(FindObjectsInactive.Include)?.SetEscUiSuppressed(true);
            var run = battleController?.Session?.Expedition?.Run;
            var allowForfeit = run == null || !run.IsTutorialRun;
            escMenu.Show(bg ?? uiIcons?.CaveBackground, allowForfeit);
        }

        void ContinueExpedition()
        {
            if (!_profile.HasActiveRun)
            {
                gameMenu?.Show(false);
                return;
            }

            if (!battleController.ResumeExpeditionFromCamp(_profile.ActiveRun))
            {
                Debug.LogWarning("[GameFlow] 断线存档损坏，已清除。");
                ActiveRunPersistence.Clear(_profile);
                SaveProfile();
                gameMenu?.Show(false);
                return;
            }

            battleController.Session.BindMetaProfile(_profile);
            _trackingExpedition = true;
            _runEndHandled = false;
            _lastCheckpointPhase = battleController.Session.Expedition?.Run.Phase;
            ShowBattle();
        }

        void OpenChampionCamp()
        {
            campScreen?.Hide();
            championCamp?.Show(_roster, _meta, _profile.AccountGold, _collection, _profile.CollectionCapacity);
        }

        void OpenCollection()
        {
            EnsureReferences();
            if (championCamp == null)
            {
                Debug.LogError("[GameFlow] 未找到 ChampionCampOverlay。");
                campScreen?.ShowToast("收藏界面未就绪。");
                return;
            }

            campScreen?.Hide();
            championCamp.ShowCollection(
                _roster,
                _meta,
                _profile.AccountGold,
                _collection,
                _profile.CollectionCapacity);
        }

        void OpenTalentCamp()
        {
            EnsureReferences();
            if (talentCamp == null)
            {
                Debug.LogError("[GameFlow] 未找到 TalentCampOverlay。请执行 Grimhand → Setup Camp UI in Scene。");
                campScreen?.ShowToast("天赋界面未就绪，请重新 Setup Camp UI。");
                campScreen?.Show(_profile.AccountGold);
                return;
            }

            campScreen?.Hide();
            talentCamp.Show(_meta);
        }

        void OpenMetaShop()
        {
            EnsureReferences();
            if (metaShop == null)
            {
                Debug.LogError("[GameFlow] 未找到 MetaShopOverlay。请执行 Grimhand → Setup Camp UI in Scene。");
                campScreen?.ShowToast("商店界面未就绪，请重新 Setup Camp UI。");
                campScreen?.Show(_profile.AccountGold);
                return;
            }

            campScreen?.Hide();
            metaShop.Show(_profile);
            GameAudioService.Instance.PlayUiShopEnter();
        }

        void OpenLibrary()
        {
            EnsureReferences();
            EnsureLibraryInitialized();
            if (libraryCodex == null)
            {
                Debug.LogError("[GameFlow] 未找到 LibraryCodexOverlay。");
                campScreen?.ShowToast("图书馆界面未就绪。");
                return;
            }

            TryRecordCodexProgress(forceSave: false);
            campScreen?.Hide();
            libraryCodex.Show(_profile);
        }

        void EnsureLibraryInitialized()
        {
            if (libraryCodex == null || battleController == null)
                return;

            libraryCodex.Initialize(
                battleController.HandCardPrefab,
                battleController.CardVisualCatalog,
                battleController.CharacterVisualCatalog,
                battleController.RelicVisualCatalog,
                battleController.UiIconCatalog,
                _definitions,
                OnOverlayClosed);
        }

        void OnShopProfileChanged()
        {
            SaveProfile();
            campScreen?.RefreshAccountGold(_profile.AccountGold);
            metaShop?.Refresh();
        }

        void OpenPortal()
        {
            CampRosterLoadoutRules.EnsureRosterStructure(_roster);
            campScreen?.Hide();
            portalOverlay?.Show(_roster, _meta);
        }

        bool CheckRosterUnlocks()
        {
            if(_roster?.Members == null)return true;
            foreach(var member in _roster.Members)
                if(member!=null && !CharacterUnlockRules.IsUnlocked(_meta,member.CharacterDefinitionId))
                {
                    // The portal hides itself before invoking BeginExpedition. Restore a
                    // visible screen before displaying validation failures.
                    ShowCamp();
                    campScreen?.ShowToast("队伍中有尚未解锁的角色，请先调整编队。");
                    return false;
                }
            return true;
        }

        void OpenTrainingGround()
        {
            if (!CheckRosterUnlocks()) return;
            CampRosterLoadoutRules.EnsureRosterStructure(_roster);
            if (_roster == null || !_roster.IsReadyForExpedition)
            {
                campScreen?.ShowToast("请先在军营配置 3 名不同角色。");
                return;
            }

            battleController.SetCampRoster(_roster);
            battleController.SetCampMeta(_meta);
            ShowBattle();
            battleController.BeginTrainingGroundFromCamp(_roster, _meta);
            _trackingTrainingGround = true;
            _trackingExpedition = false;
            _runEndHandled = false;
            _lastCheckpointPhase = ExpeditionPhase.InBattle;
        }

        void OnOverlayClosed()
        {
            if (championCamp != null && championCamp.IsOpen)
                return;

            if (talentCamp != null && talentCamp.IsOpen)
                return;

            if (portalOverlay != null && portalOverlay.IsOpen)
                return;

            if (metaShop != null && metaShop.IsOpen)
                return;

            if (libraryCodex != null && libraryCodex.IsOpen)
                return;

            if (settingsOverlay != null && settingsOverlay.IsOpen)
                return;

            if (escMenu != null && escMenu.IsOpen)
                return;

            campScreen?.Show(_profile.AccountGold);
            RefreshCampHeroes();
        }

        /// <summary>营地里站着的就是当前编队。</summary>
        void RefreshCampHeroes() =>
            campScreen?.SetHeroes(_roster, battleController.CharacterVisualCatalog);

        void OnRosterSaved(CampRosterState roster)
        {
            _roster = roster;
            _profile.Roster = roster;
            battleController.SetCampRoster(_roster);
            RefreshCampHeroes();
            SaveProfile();
        }

        void OnCollectionSaved(CampCollectionState collection)
        {
            _collection = collection;
            _profile.Collection = collection;
            SaveProfile();
        }

        void OnAccountGoldChanged(int accountGold)
        {
            _profile.AccountGold = accountGold;
            SaveProfile();
            campScreen?.RefreshAccountGold(accountGold);
        }

        void OnMetaSaved(CampMetaState meta)
        {
            _meta = meta;
            _profile.Meta = meta;
            battleController.SetCampMeta(_meta);
            SaveProfile();
        }

        void BeginExpedition()
        {
            if (!CheckRosterUnlocks()) return;
            if (_roster == null || !_roster.IsReadyForExpedition)
            {
                campScreen?.ShowToast("请先在军营配置 3 名不同角色。");
                ShowCamp();
                return;
            }

            if (CampCollectionRules.BlocksExpeditionStart(_collection, _profile.CollectionCapacity))
            {
                campScreen?.ShowToast(
                    $"军营收藏超出上限（{_collection.Count}/{_profile.CollectionCapacity}），请整理后再出发。");
                ShowCamp();
                return;
            }

            // 每趟远征都从第 1 层出发，沿同一张图越走越深
            _activeMapStartLayer = 1;
            battleController.SetCampRoster(_roster);
            battleController.SetCampMeta(_meta);
            ShowBattle();
            battleController.BeginExpeditionFromCamp(_roster, _activeMapStartLayer);

            var engine = battleController.Session.Expedition;
            if (engine != null)
            {
                battleController.Session.BindMetaProfile(_profile);
                ActiveRunPersistence.BeginNewRun(_profile, engine, _activeMapStartLayer);
                _trackingTrainingGround = false;
                _trackingExpedition = true;
                _runEndHandled = false;
                _lastCheckpointPhase = engine.Run.Phase;
                SaveProfile();
            }
        }

        void BeginTutorialExpedition()
        {
            gameMenu?.Hide();
            escMenu?.Hide();
            campScreen?.Hide();
            championCamp?.Hide();
            talentCamp?.Hide();
            portalOverlay?.Hide();
            metaShop?.Hide();
            libraryCodex?.Hide();
            settingsOverlay?.Hide();

            // 祭坛刻印普通卡需 100 局外金；教程保证至少 300
            if (_profile != null && _profile.AccountGold < 300)
                _profile.AccountGold = 300;

            battleController.SetCampRoster(_roster);
            battleController.SetCampMeta(_meta);
            ShowBattle();
            battleController.BeginTutorialFromCamp(_roster);

            var engine = battleController.Session.Expedition;
            if (engine != null)
            {
                battleController.Session.BindMetaProfile(_profile);
                ActiveRunPersistence.BeginNewRun(_profile, engine, mapStartLayer: 1);
                _trackingTrainingGround = false;
                _trackingExpedition = true;
                _runEndHandled = false;
                _lastCheckpointPhase = engine.Run.Phase;
                SaveProfile();
            }
        }

        void ShowComingSoon(string feature)
        {
            campScreen?.ShowToast($"{feature} — 即将开放");
        }

        void OnSessionChanged()
        {
            var achievementEngine=battleController?.Session?.Expedition;
            if(_trackingExpedition && !_trackingTrainingGround && achievementEngine?.Run.Phase==ExpeditionPhase.InBattle)
            {
                var before=_profile?.Achievements?.Unlocked.Count??0;
                AchievementRules.OnBattleProgress(achievementEngine.Run,_profile,battleController.Session.Engine?.State);
                if((_profile?.Achievements?.Unlocked.Count??0)!=before)SaveProfile();
            }
            TryRecordCodexProgress(forceSave: true);

            if (_trackingTrainingGround)
            {
                // 训练场结束由 BattleSession.ReturnToCampRequested 回调处理
                return;
            }

            if (!_trackingExpedition)
                return;

            var expedition = battleController.Session.Expedition;
            if (expedition == null)
                return;

            var phase = expedition.Run.Phase;
            if (phase is ExpeditionPhase.RunComplete or ExpeditionPhase.RunFailed)
            {
                if (!_runEndHandled)
                {
                    _runEndHandled = true;
                    FinalizeExpeditionRun(expedition.Run);
                    campScreen?.RefreshAccountGold(_profile.AccountGold);
                }

                return;
            }

            if (_lastCheckpointPhase != phase)
            {
                _lastCheckpointPhase = phase;
                SaveActiveRunCheckpoint();
                return;
            }

            if (phase is not ExpeditionPhase.InBattle)
                SaveActiveRunCheckpoint();
        }

        void FinalizeExpeditionRun(ExpeditionRunState run)
        {
            AchievementRules.OnRunEnded(run,_profile);
            MetaEconomySync.SyncMetaGoldFromRun(_profile, run);
            RunSettlementRules.ApplyRunEndMetaRewards(run, _meta);
            if (run?.Relics != null)
                CodexProgressRules.RecordRelicsFromRun(_profile.Codex, run.Relics);

            if (run != null && run.IsTutorialRun && run.Phase == ExpeditionPhase.RunComplete)
            {
                _profile.HasCompletedTutorial = true;
                _completedTutorialThisReturn = true;
            }

            ActiveRunPersistence.Clear(_profile);
            _trackingExpedition = false;
            _lastCheckpointPhase = null;
            SaveProfile();
        }

        void TryRecordCodexProgress(bool forceSave)
        {
            if (_profile?.Codex == null || battleController?.Session == null)
                return;

            var changed = false;
            var battleConfig = battleController.Session.Engine?.State?.Config;
            if (battleConfig != null)
                changed |= CodexProgressRules.RecordFromBattleConfig(_profile.Codex, battleConfig);

            var run = battleController.Session.Expedition?.Run;
            if (run?.Relics != null)
                changed |= CodexProgressRules.RecordRelicsFromRun(_profile.Codex, run.Relics);

            if (changed && forceSave)
                SaveProfile();
        }

        void SaveActiveRunCheckpoint()
        {
            var engine = battleController.Session.Expedition;
            if (engine == null || engine.Run.Phase is ExpeditionPhase.RunComplete or ExpeditionPhase.RunFailed)
                return;

            // 局中断线前：把当前战斗里的虚化/消耗等计数写回远征 Run，再落盘
            var battleState = battleController.Session.Engine?.State;
            if (battleState != null)
                engine.SyncV09BattleCountersFromBattleState(battleState);

            TryRecordCodexProgress(forceSave: false);
            ActiveRunPersistence.UpdateCheckpoint(_profile, engine);
            SaveProfile();
        }

        public void SaveProfile()
        {
            if (_saveService == null || _profile == null)
                return;

            ReconcileAchievements();
            _achievementSync?.Bind(_profile);

            if (!_saveService.TrySave(_profile, out var error))
            {
                Debug.LogWarning($"[GameFlow] 存档失败: {error}");
                return;
            }

            var push = SteamCloudProfileSync.PushFromLocal(_saveService.Storage);
            if (push.Result == SteamCloudSyncResult.Kind.Failed)
                Debug.LogWarning($"[GameFlow] Steam Cloud push: {push.Message}");
        }

        void ReconcileAchievements()
        {
            if(_profile==null)return;
            AchievementRules.ReconcilePermanent(_profile.Achievements,_profile.Meta,_profile.Collection);
            var expedition=battleController?.Session?.Expedition;
            if(_trackingExpedition && !_trackingTrainingGround && expedition!=null)
                AchievementRules.CheckRunProgress(expedition.Run,_profile,expedition.Config);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                if (_trackingExpedition)
                    SaveActiveRunCheckpoint();
                SaveProfile();
            }
        }

        void OnApplicationQuit()
        {
            if (_trackingExpedition)
                SaveActiveRunCheckpoint();
            SaveProfile();
        }

        void EnsureReferences()
        {
            if (battleController == null)
                battleController = GetComponent<BattleScreenController>();

            if (gameMenu == null)
                gameMenu = FindAnyObjectByType<GameMenuView>(FindObjectsInactive.Include);

            if (escMenu == null)
                escMenu = FindAnyObjectByType<ExpeditionEscMenuView>(FindObjectsInactive.Include);

            if (settingsOverlay == null)
                settingsOverlay = FindAnyObjectByType<GameSettingsOverlayView>(FindObjectsInactive.Include);

            if (campScreen == null)
                campScreen = FindAnyObjectByType<CampScreenView>(FindObjectsInactive.Include);

            var canvasRoot = campScreen != null
                ? campScreen.transform.parent
                : FindAnyObjectByType<Canvas>()?.transform;

            if (gameMenu == null && canvasRoot != null)
                gameMenu = CampOverlayBootstrap.EnsureOverlay<GameMenuView>(canvasRoot, "GameMenu");

            if (escMenu == null && canvasRoot != null)
                escMenu = CampOverlayBootstrap.EnsureOverlay<ExpeditionEscMenuView>(
                    canvasRoot, "ExpeditionEscMenu");

            if (settingsOverlay == null && canvasRoot != null)
                settingsOverlay = CampOverlayBootstrap.EnsureOverlay<GameSettingsOverlayView>(
                    canvasRoot, "GameSettingsOverlay");

            if (championCamp == null)
                championCamp = FindAnyObjectByType<ChampionCampOverlayView>(FindObjectsInactive.Include);

            if (talentCamp == null && canvasRoot != null)
                talentCamp = CampOverlayBootstrap.EnsureOverlay<TalentCampOverlayView>(canvasRoot, "TalentCampOverlay");

            if (talentCamp == null)
                talentCamp = FindAnyObjectByType<TalentCampOverlayView>(FindObjectsInactive.Include);

            if (portalOverlay == null)
                portalOverlay = FindAnyObjectByType<PortalOverlayView>(FindObjectsInactive.Include);

            if (metaShop == null && canvasRoot != null)
                metaShop = CampOverlayBootstrap.EnsureOverlay<MetaShopOverlayView>(canvasRoot, "MetaShopOverlay");

            if (metaShop == null)
                metaShop = FindAnyObjectByType<MetaShopOverlayView>(FindObjectsInactive.Include);

            if (libraryCodex == null && canvasRoot != null)
                libraryCodex = CampOverlayBootstrap.EnsureOverlay<LibraryCodexOverlayView>(
                    canvasRoot, "LibraryCodexOverlay");

            if (libraryCodex == null)
                libraryCodex = FindAnyObjectByType<LibraryCodexOverlayView>(FindObjectsInactive.Include);
        }

        void InitializeAudio()
        {
            AudioCatalogSO catalog = null;
#if UNITY_EDITOR
            catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioCatalogSO>(
                "Assets/_Project/Resources/AudioCatalog_Demo.asset");
#endif
            if (catalog == null)
                catalog = Resources.Load<AudioCatalogSO>("AudioCatalog_Demo");

            GameAudioService.Ensure(catalog);
        }
    }
}
