using Il2CppAssets.Scripts.Data;
using Il2CppAssets.Scripts.Data.MapSets;
using Il2CppAssets.Scripts.Unity.Menu;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Main.MapSelect;
using Il2CppAssets.Scripts.Unity.UI_New.Main.DifficultySelect;
using Il2CppAssets.Scripts.Unity.UI_New.Main.ModeSelect;
using Il2CppAssets.Scripts.Unity.UI_New.Popups;
using UnityEngine.UI;

namespace BloonsAgent;

public sealed partial class Agent
{
    private readonly SoloMapMenuGuard soloNavigation = new();
    private static long NativePointer(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? value)=>value?.Pointer.ToInt64()??0;

    private static Button? ExactSoloMenuButton(GameMenu menu,string expected)
    {
        var scene=menu.gameObject.scene;
        if(!scene.IsValid()||!scene.isLoaded)return null;
        var buttons=scene.GetRootGameObjects().ToList().Where(r=>r!=null&&r.activeInHierarchy)
            .SelectMany(r=>r.GetComponentsInChildren<Button>(false).ToList()).Where(b=>Usable(b))
            .Where(b=>b.onClick.GetPersistentEventCount()==1&&SoloMapMenuGuard.ExactButtonBinding(expected,
                b.onClick.GetPersistentMethodName(0),NativePointer(b.onClick.GetPersistentTarget(0)),NativePointer(menu),1))
            .GroupBy(NativePointer).Select(g=>g.First()).ToArray();
        return buttons.Length==1?buttons[0]:null;
    }
    private static Button? ExactCategoryOk(GameObject? popupObject,GameObject? okObject)
    {
        if(!Visible(popupObject)||!Visible(okObject))return null;
        var expected=PopupButton(okObject);
        if(!Usable(expected)||!okObject!.transform.IsChildOf(popupObject!.transform)||
            !expected!.transform.IsChildOf(popupObject.transform))return null;
        // Count the entire visible active popup, not just the OK subtree. Even an independent
        // disabled but visible button is another control and must block this narrow route.
        // A native resolving ancestor of the OK object is included only when it belongs to this popup.
        var buttons=popupObject.GetComponentsInChildren<Button>(false).ToList()
            .Where(b=>b!=null&&b.gameObject.activeInHierarchy).ToArray();
        var chosen=buttons.Length==1?buttons[0]:null;
        return SoloMapMenuGuard.ExactNativeOk(true,NativePointer(expected),buttons.Length,NativePointer(chosen),Usable(chosen))?chosen:null;
    }
    private void ObserveSoloNavigation()
    {
        if(soloNavigation.Bound)soloNavigation.Observe(NativePointer(CurrentMenu),Popup,SoloMenuBusy,Ready);
    }
    private object SoloMapMenu(JsonElement j,bool submit)
    {
        var menu=CurrentMenu;string screen=Menu;string type=menu?.GetIl2CppType().Name??"";
        long now=Environment.TickCount64;
        bool busy=SoloMenuBusy||now-lastMenuPress<350;
        bool coop=(screen is "MapSelectUI" or "DifficultySelectUI" or "ModeSelectUI" or "HeroDetailsUI")&&
            (InGameData.Editable?.selectedCoopMode==true||InGameData.Editable?.selectedCouchMode==true);
        bool context=!Ready&&phase=="menu"&&!busy&&MenuVisible(menu)&&Game.Player!=null&&!coop;
        string? mapId=InGameData.Editable?.selectedMap,difficulty=InGameData.Editable?.selectedDifficulty;
        var choices=new List<object>();var categoryProgress=new List<object>();
        var actions=new Dictionary<string,Action>(StringComparer.Ordinal);var identities=new List<string>();
        object? category=null,popupInfo=null;long popupPointer=0,okObjectPointer=0;bool categoryNoticePending=false;
        void Add(string key,Button? button)
        {
            if(!Usable(button)||actions.ContainsKey(key))return;
            actions.Add(key,()=>Press(button));identities.Add(key+":"+NativePointer(button));
        }
        void AddNative(string key,Component control,Action action)
        {
            if(!MenuVisible(control)||actions.ContainsKey(key))return;
            actions.Add(key,action);identities.Add(key+":"+NativePointer(control));
        }
        if(context&&(screen is "MainMenu" or "MainMenuUi" or "MapSelectUI")&&Game.Player.Data.mapInfo is {} info)
        {
            foreach(var d in Enum.GetValues<MapDifficulty>())
                categoryProgress.Add(new {id=d.ToString(),unlocked=info.IsMapDifficultyUnlocked(d),requiredNative=info.CompletedMapsRequiredToUnlock(d),
                    totalCompletedMapsNative=info.GetCompletedMapCount(),categoryCompletedMapsNative=info.GetCompletedMapDifficultyCount(d)});
        }
        if(context&&screen=="MapSelectUI"&&menu?.TryCast<MapSelectScreen>() is {} maps&&maps.mapSelectTransition is {} trans)
        {
            int selected=Il2CppAssets.Scripts.Unity.UI_New.Transitions.MapSelectTransition.selectedMapDifficultyIndex;
            var names=Enum.GetNames<MapDifficulty>();
            string? name=selected>=0&&selected<names.Length?names[selected]:null;
            bool? unlockedCategory=name!=null&&Game.Player.Data.mapInfo!=null?Game.Player.Data.mapInfo.IsMapDifficultyUnlocked((MapDifficulty)selected):null;
            var bar=trans.difficultyLockFillBar;
            string? raw=MenuVisible(bar?.count)?SafeLabel(bar.count.text,60):null;
            var count=SoloMapMenuGuard.InterpretCount(raw);
            int? selectedCount=trans.selectedMaps?.Count,categoryCount=null;
            if(name!=null&&trans.mapCounts!=null&&trans.mapCounts.TryGetValue((MapDifficulty)selected,out var nativeCount))categoryCount=nativeCount;
            int? mapCount=SoloMapMenuGuard.PageMapCount(trans.searchMode,selectedCount,categoryCount);
            int? pages=mapCount.HasValue?Il2CppAssets.Scripts.Unity.UI_New.Transitions.MapSelectTransition.PageCount(mapCount.Value):null;
            category=new {id=name,selectedIndex=selected,unlocked=unlockedCategory,lockFillBarFlag=bar?.isLocked,visible=MenuVisible(bar)&&bar.isShowing,
                countText=raw,count.current,count.required,count.remaining,pageCount=pages,mapCount,selectedCount,categoryCount,
                searchMode=trans.searchMode,startingIndex=Il2CppAssets.Scripts.Unity.UI_New.Transitions.MapSelectTransition.startingIndex,
                unlockPopupShowing=trans.mapDifficultyUnlockPopupShowing};
            categoryNoticePending=trans.mapDifficultyUnlockPopupShowing;
            if(Popup)
            {
                if(PopupScreen.instance.TryGetActivePopup(out var active)&&active!=null&&active.IsActive&&active.TryCast<MapDifficultyUnlockPopup>() is {} notice)
                {
                    var ok=ExactCategoryOk(active.gameObject,active.okObj);okObjectPointer=NativePointer(active.okObj);int activeCount=PopupScreen.instance.AllActivePopups().ToList().Count;
                    bool cash=Visible(active.cashObj)||Visible(active.currentCashInfo),cancel=Visible(active.cancelObj),spinner=Visible(active.spinnerObj);
                    popupPointer=NativePointer(active);
                    popupInfo=new {type=active.GetIl2CppType().Name,cash,cancel,spinner,activeCount,count=SafeLabel(notice.count?.text??"",60)};
                    if(SoloMapMenuGuard.CategoryNotice(trans.mapDifficultyUnlockPopupShowing,active.GetIl2CppType().Name,activeCount,cash,cancel,spinner,Usable(ok)))
                        Add("dismiss_category_unlock",ok);
                }
            }
            else if(!trans.mapDifficultyUnlockPopupShowing)
            {
                for(int idx=0;idx<trans.difficultyToggles.Length&&idx<names.Length;idx++)
                {
                    int i=idx;var toggle=trans.difficultyToggles[i];if(!MenuVisible(toggle))continue;
                    choices.Add(new {kind="category",id=names[i],selected=i==selected,usable=Usable(toggle)});
                    if(i!=selected&&Usable(toggle))AddNative("category:"+names[i],toggle,()=>toggle.isOn=true);
                }
                var buttons=trans.mapButtons.ToList().Where(b=>b!=null&&MenuVisible(b)&&!string.IsNullOrWhiteSpace(b.mapId)).ToArray();
                foreach(var b in buttons.Where(b=>buttons.Count(x=>x.mapId==b.mapId)==1))
                {
                    bool standard=GameData.Instance.mapSet.StandardMaps.ToList().Any(m=>m.id==b.mapId);
                    bool unlocked=standard&&!b.isLocked&&Game.Player.IsMapUnlocked(b.mapId);
                    bool saved=b.savedData||Game.Player.Data.GetSavedMap(b.mapId,out _);
                    object? saveInfo=null;
                    if(saved&&Game.Player.Data.GetSavedMap(b.mapId,out var save)&&save!=null)
                        saveInfo=new {compatible=save.IsCompatible()&&save.gameType==Il2CppAssets.Scripts.Models.GameType.Standard&&save.mapName==b.mapId,difficulty=save.mapDifficulty,mode=save.modeName};
                    bool legal=SoloMapMenuGuard.CanSelectMap(unlockedCategory==true,standard,unlocked,saved,Usable(b.button));
                    choices.Add(new {kind="map",id=b.mapId,name=SafeLabel(b.mapName?.text??"",120),locked=!unlocked,saved,usable=legal,saveInfo});
                    if(legal)Add("map:"+b.mapId,b.button);
                }
                if(name!=null&&unlockedCategory==true&&pages>1){AddNative("page_next",trans,trans.NextPage);AddNative("page_prev",trans,trans.PrevPage);}
            }
        }
        if(context&&!Popup)
        {
            bool standardMap=mapId!=null&&GameData.Instance.mapSet.StandardMaps.ToList().Any(m=>m.id==mapId);
            bool mapUnlocked=standardMap&&Game.Player.IsMapUnlocked(mapId!);
            bool noSave=mapUnlocked&&!Game.Player.Data.GetSavedMap(mapId!,out _);
            if((screen is "MainMenu" or "MainMenuUi")&&menu?.TryCast<MainMenu>() is {} main&&MainReady())Add("play",main.playBtn);
            else if(screen=="DifficultySelectUI"&&menu?.TryCast<DifficultySelectScreen>() is {} d&&mapUnlocked)
            {
                foreach(var item in new[]{("Easy",d.easyBtn,nameof(DifficultySelectScreen.OnEasyClicked)),("Medium",d.mediumBtn,nameof(DifficultySelectScreen.OnMediumClicked)),("Hard",d.hardBtn,nameof(DifficultySelectScreen.OnHardClicked))})
                {
                    var button=item.Item2;var alternative=ExactSoloMenuButton(d,item.Item3);
                    bool unlocked=Game.Player.IsModeUnlocked(mapId!,item.Item1,"Standard",false);
                    bool direct=SoloMapMenuGuard.CanSelectMode(true,mapUnlocked,noSave,unlocked,Usable(button));
                    bool alternate=SoloMapMenuGuard.CanSelectMode(true,mapUnlocked,noSave,unlocked,Usable(alternative));
                    choices.Add(new {kind="difficulty",id=item.Item1,unlocked,saved=!noSave,usable=direct||alternate,nativeEnabled=Usable(button)});
                    if(direct)Add("difficulty:"+item.Item1,button);else if(alternate)Add("difficulty:"+item.Item1,alternative);
                }
            }
            else if(screen=="ModeSelectUI"&&menu?.TryCast<ModeScreen>() is {} modes&&mapUnlocked&&difficulty!=null)
            {
                var visibleModes=modes.GetComponentsInChildren<ModeButton>(false).ToList().Where(b=>b!=null&&MenuVisible(b)&&!string.IsNullOrWhiteSpace(b.modeType)).ToArray();
                foreach(var b in visibleModes.Where(b=>visibleModes.Count(x=>x.modeType==b.modeType)==1))
                {
                    bool known=SoloMapMenuGuard.KnownMode(difficulty,b.modeType);
                    string native=SoloMapMenuGuard.CanonicalMode(difficulty,b.modeType);
                    bool unlocked=known&&Game.Player.IsModeUnlocked(mapId!,difficulty,native,false);
                    bool legal=SoloMapMenuGuard.CanSelectMode(known,mapUnlocked,noSave,unlocked,Usable(b.button));
                    choices.Add(new {kind="mode",id=b.modeType,canonical=native,requires=b.unlockMode,uiState=b.currentState,unlocked,saved=!noSave,usable=legal});
                    if(legal)Add("mode:"+b.modeType,b.button);
                }
                var standard=difficulty switch {"Easy"=>modes.easyStandardBtn,"Medium"=>modes.medStandardBtn,"Hard"=>modes.hardStandardBtn,_=>null};
                bool standardUnlocked=Game.Player.IsModeUnlocked(mapId!,difficulty,"Standard",false);
                if(SoloMapMenuGuard.CanSelectMode(SoloMapMenuGuard.KnownMode(difficulty,"Standard"),mapUnlocked,noSave,standardUnlocked,Usable(standard))&&
                    !actions.Keys.Any(k=>k=="mode:Standard"||k=="mode:"+difficulty))Add("mode:Standard",standard);
            }
            if(!categoryNoticePending&&CanBackSoloMenu(menu,screen,type,busy))AddNative("menu_back",menu!,()=>MenuManager.instance.Back());
        }
        string? signature=actions.Count==0?null:JsonSerializer.Serialize(new {screen,type,mapId,difficulty,category,popupInfo,popupPointer,okObjectPointer,choices,controls=identities.OrderBy(x=>x).ToArray()});
        if(submit)
        {
            string key=Arg(j,"action");
            Require(signature!=null&&actions.ContainsKey(key)&&soloNavigation.Consume(signature,NativePointer(menu),Popup,Arg(j,"token"),now),"Stale, blocked or unavailable native menu action; refresh native_menu_state");
            actions[key]();lastMenuPress=now;return new {submitted=key,screen};
        }
        return new {version=ModVersion,screen,type,popup=Popup,busy,coop,map=mapId,difficulty,category,categoryProgress,popupInfo,choices,
            actions=actions.Keys.ToArray(),token=soloNavigation.Bind(signature,NativePointer(menu),Popup,now)};
    }
}