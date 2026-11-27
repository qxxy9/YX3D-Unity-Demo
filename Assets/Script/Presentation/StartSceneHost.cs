// L4 表现层 · 开始场景的宿主（S68）
//
// 【为什么从"覆盖层"改成"独立场景"】
// 覆盖层方案能跑，但它有一个结构性代价：**游戏世界在开始界面之前就已经建好了**。
// 于是不得不加三处补丁 —— 锁输入、抑制存档、把"真正开局"推迟到点击之后。
// 而且从今往后每一段 Update 里的逻辑都要记得判断"玩家是不是还没开始"
// （存档点、节点清扫、节点触发……漏一个就是"菜单界面上莫名其妙打了一场"）。
//
// 换成独立场景之后，这些问题不是被修好，而是**不存在**：SampleScene 里没有
// "还没开始的局"这种东西，它的一切逻辑都只在"玩家已经在玩"时运行。
//
// 【为什么这个场景里只有一个空物体】Canvas / EventSystem / 字体全部由 UiRoot 运行时自建
// （见 UiRoot 文件头：现阶段铁律是"点 Play 就能跑"）。所以场景本身不需要任何美术摆件，
// 也就不需要维护一个会过期的 .unity。相机是唯一例外 —— 没有相机时 Unity 会警告
// "No cameras rendering"，且背景色不确定。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Yx3d.Content;
using Yx3d.Logic;
using Yx3d.Orchestration;

/// <summary>
/// 跨场景的"玩家在开始界面做了什么"（S68）。
///
/// 【为什么用 static】它必须活过一次 LoadScene —— 开始界面在 StartScene，
/// 而"继续 / 新的一局"要在 SampleScene 里被消费。除此之外没有别的地方读写它。
///
/// 【为什么不用 PlayerPrefs】那会把"这次点击"写成持久状态，下次启动可能读到上一次的意图。
/// 这是一个**一次性的意图**，就该活在一次进程生命周期里。
/// </summary>
public static class StartIntent
{
    private static bool _pending;
    private static bool _newRun;
    private static string _characterId;

    /// <summary>
    /// 玩家在开始界面选的角色 id（S102）。空 = 没选（直接按 Play / 继续游戏）。
    ///
    /// 【为什么它不被 Consume 清掉】Consume 发生在 GameFlowHost 装配的**很早**一段，
    /// 而"读哪个角色"要用到它的时候，装配已经往后走了几十行 —— 清掉就等于丢信息。
    /// 它跟着"新局"这条意图活：下一次 RequestNewRun 会覆盖它，RequestContinue 会清空它。
    /// 所以不存在"上次选的角色泄漏到下一次"。
    /// </summary>
    public static string CharacterId { get { return _characterId; } }

    public static void RequestContinue()
    {
        _pending = true;
        _newRun = false;
        _characterId = null;      // 继续游戏 = 用存档里的角色，不采纳界面上选过的
    }

    public static void RequestNewRun(string characterId)
    {
        _pending = true;
        _newRun = true;
        _characterId = characterId;
    }

    /// <summary>取走意图。返回 false = 没有意图（直接在主场景按 Play 的情况）。</summary>
    public static bool Consume(out bool newRun)
    {
        newRun = _newRun;
        bool had = _pending;
        _pending = false;
        _newRun = false;
        return had;
    }
}

public class StartSceneHost : MonoBehaviour
{
    [Tooltip("进游戏后加载的场景名。留空则用 Build Settings 里的下一个场景。")]
    [SerializeField] private string gameSceneName = "SampleScene";

    private CharacterSelectView _select;
    private CodexView _codex;

    private void Start()
    {
        string error;
        RunSnapshot save = SaveService.LoadOrNull(out error);

        // 【S75：场景里有现成的就用它】用「Tools > Bake Start UI To Scene」烘焙过之后，
        // 界面就是场景里的真实对象，运行时只接管、不重建 —— 否则在编辑器里调的布局
        // 每次 Play 都会被代码覆盖回原样。
        StartOverlayView view = FindBakedOverlay();
        if (view == null)
        {
            RectTransform layer = UiRoot.CreateLayer("StartUI", false);
            view = StartOverlayView.Create(layer);
        }

        view.ContinueClicked = OnContinue;
        view.NewRunClicked = OnNewRun;

        string summary;
        if (save != null)
        {
            summary = "上次进度　第 " + save.Act + " 层　·　HP " + save.PlayerHp + "/" + save.PlayerMaxHp
                      + "　·　牌组 " + save.Deck.Count + " 张　·　遗物 " + save.Relics.Count + " 件"
                      + (string.IsNullOrEmpty(save.PendingNodeId) ? "" : "　·　有一场战斗未打完");
        }
        else
        {
            summary = string.IsNullOrEmpty(error) || error == "没有存档"
                ? "新的一局" : "存档不可用（" + error + "），将开始新的一局";
        }

        view.Show(save != null, summary, "存档：" + SaveService.FilePath);

        // ——— S102：角色选择层 ———
        // 独立一层（而不是塞进 StartUI 里）：它是"新的一局"这条路上的**第二步**，
        // 只在点击之后才出现。单独一层保证它会盖在开始界面之上，而不是取决于
        // 两个视图在同一个父节点里的兄弟顺序。
        _select = CharacterSelectView.Create(UiRoot.CreateLayer("SelectUI", false), BuildChoices());
        _select.Chosen = OnCharacterChosen;
        _select.Cancelled = OnSelectCancelled;
        _select.Close();   // 先收起，点"新的一局"再打开

        // ——— S104：图鉴 ———
        // 建在 SelectUI 之后 ⇒ 层序最上。它和角色选择不会同时开，所以顺序只影响"万一同时开谁压谁"。
        //
        // 【★ 为什么要 try/catch】2026-11-23 真炸过：CodexView.Build 里有一行
        // `close.GetComponent<Image>()`，而那个 Image 挂在子物体上 —— 直接 NullReferenceException。
        // 后果不是"图鉴打不开"，而是**整个开始界面红字**：因为这一行在 Start 里，
        // 异常一抛，后面的 `view.CodexClicked = ...` 以及所有初始化全部被跳过。
        // 一个可选面板的构建失败，不该让"继续 / 新的一局"跟着一起废掉。
        try
        {
            _codex = CodexView.Create(UiRoot.CreateLayer("CodexUI", false));
            view.CodexClicked = OnCodexClicked;
        }
        catch (System.Exception codexError)
        {
            Debug.LogError("[StartScene] 图鉴构建失败（开始/继续不受影响，只是没有图鉴）：\n" + codexError);

            // 半成品层要收掉：否则屏幕上会留着画了一半的图鉴，看起来像"界面坏了"。
            GameObject broken = GameObject.Find("CodexUI");
            if (broken != null) Destroy(broken);

            _codex = null;
        }

        Debug.Log("[StartScene] 找到存档：" + (save != null ? "是（seed " + save.Seed + "）" : "否")
                  + (string.IsNullOrEmpty(error) ? "" : "　[" + error + "]"));
    }

    /// <summary>
    /// 找场景里烘焙好的那套开始界面（S75）。
    ///
    /// 【找不到或层级残缺时，要把那份残缺的删掉再返回 null】
    /// 调用方会回退到代码构建，如果残缺的那份还留着，画面上会同时出现两套界面 ——
    /// 那种"看起来只是重影"的问题最难查。
    /// </summary>
    private StartOverlayView FindBakedOverlay()
    {
        GameObject layer = GameObject.Find("StartUI");
        if (layer == null) return null;

        Transform overlay = layer.transform.Find("StartOverlay");
        if (overlay == null) return null;

        StartOverlayView view = overlay.GetComponent<StartOverlayView>();
        if (view != null && view.BindExisting()) return view;

        Destroy(layer);
        return null;
    }

    private void OnContinue()
    {
        StartIntent.RequestContinue();
        LoadGameScene();
    }

    /// <summary>
    /// 「新的一局」→ **先选角色**，不直接开局。
    ///
    /// 【为什么删档要挪到选完角色之后】删档是不可逆的。如果玩家点了"新的一局"、
    /// 进了角色选择又想反悔（点返回），那次删除就白删了 —— 明明什么都没开始。
    /// 现在删档发生在"真的要以某个角色开局"那一刻。
    /// </summary>
    private void OnNewRun()
    {
        if (_select == null)
        {
            // 理论上不会发生（Start 里建好了）。保底：直接开局，别把玩家卡在菜单上。
            Debug.LogWarning("[StartScene] 角色选择界面缺失，直接按默认角色开局。");
            OnCharacterChosen(PrototypeContent.DefaultCharacter().Id);
            return;
        }

        _select.Open();
    }

    private void OnSelectCancelled()
    {
        if (_select != null) _select.Close();
    }

    private void OnCodexClicked()
    {
        if (_codex != null) _codex.Open();
    }

    private void OnCharacterChosen(string characterId)
    {
        if (string.IsNullOrEmpty(characterId)) characterId = PrototypeContent.DefaultCharacter().Id;

        // 先删档再切场景：切过去之后 GameFlowHost 会读到"没有存档"，自然开新局。
        SaveService.Delete();
        StartIntent.RequestNewRun(characterId);
        LoadGameScene();
    }

    /// <summary>
    /// 把角色表翻译成**已经拼好文字**的选择卡片（S102）。
    ///
    /// 【为什么摘要在这里拼，不在 View 里拼】View 是纯渲染层，它不该认识 CardSpec / RelicSpec。
    /// 而"摘要写什么"必须和"实际发什么"同源 —— 所以它读的是**同一份**角色定义，
    /// 起手牌组与初始遗物都从 CharacterSpec 里来，不另写一份文案。
    /// </summary>
    private static List<CharacterChoice> BuildChoices()
    {
        IRelicCatalog relics = PrototypeContent.BuildRelics();
        List<CharacterSpec> heroes = PrototypeContent.BuildCharacters();

        List<CharacterChoice> list = new List<CharacterChoice>(heroes.Count);
        for (int i = 0; i < heroes.Count; i++)
        {
            CharacterSpec hero = heroes[i];

            CharacterChoice c = new CharacterChoice();
            c.Id = hero.Id;
            c.Name = hero.DisplayName;
            c.AccentHex = hero.AccentHex;

            // 【S102c：只留描述与遗物】
            // 血量 / 能量 / 手牌 / 起手牌组都不再上卡片：数字对一个还没打过的玩家没有决策价值，
            // 七张起手牌的名字串在一起比立绘难读得多。想表达"谁更脆"，靠的是描述那句。
            c.Tagline = FirstSentence(hero.Tagline);

            // 遗物：名字 + **括号里一句效果**（S102d）。
            // 名字本身不传达任何信息（"铁环"是什么？），而效果正好是选角色时要看的那条 ——
            // 它还是这两个角色最早能感觉到的差异（开场 6 甲 / 每回合多抽一张）。
            // 文字直接取遗物表的 Description，不另写一份（写两份，改一处就漏一处）。
            c.RelicLine = "遗物　" + RelicSummary(hero.StartingRelics, relics);

            list.Add(c);
        }

        return list;
    }

    private static string RelicSummary(List<string> ids, IRelicCatalog catalog)
    {
        if (ids == null || ids.Count == 0) return "无";

        string text = "";
        for (int i = 0; i < ids.Count; i++)
        {
            RelicSpec spec = null;
            bool found = catalog != null && catalog.TryGet(ids[i], out spec) && spec != null;

            string name = found ? spec.DisplayName : ids[i];
            string desc = found ? spec.Description : "";

            if (i > 0) text += "、";
            text += name;
            // 用 "—" 而不是括号：遗物描述本身常带括号（"手牌上限 +1（每回合多抽一张）"），
            // 外面再套一层会变成"（…（…））"，读起来像配错了。
            if (!string.IsNullOrEmpty(desc)) text += "　—　" + desc;
        }
        return text;
    }

    /// <summary>取第一句（按中文句号/英文句点切）。空串原样返回。</summary>
    private static string FirstSentence(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        int cut = text.IndexOf('。');
        if (cut < 0) cut = text.IndexOf('.');

        return cut > 0 ? text.Substring(0, cut) : text;
    }

    private void LoadGameScene()
    {
        string target = gameSceneName;
        if (string.IsNullOrEmpty(target))
        {
            // 兜底：Build Settings 里的下一个。留这个分支是因为"场景改名"是常事，
            // 而报错信息比"黑屏"有用得多。
            int next = SceneManager.GetActiveScene().buildIndex + 1;
            string path = next < SceneManager.sceneCountInBuildSettings
                ? UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex(next)
                : null;
            target = string.IsNullOrEmpty(path) ? null : System.IO.Path.GetFileNameWithoutExtension(path);
        }

        if (string.IsNullOrEmpty(target))
        {
            Debug.LogError("[StartScene] 没有可加载的游戏场景（Build Settings 里缺，或 gameSceneName 为空）");
            return;
        }

        SceneManager.LoadScene(target);
    }
}
