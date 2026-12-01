// 表现层 · UI 点击音（S128）
//
// 【为什么要"全局"接，而不是给每个按钮加监听】
// 项目没有统一的按钮工厂 —— 各 View 自己 AddComponent<Button>()，
// 全项目几十处。逐个接监听意味着：以后新加一个按钮就会漏掉，
// 而且没人会发现"这个按钮为什么没声音"。
//
// 这里换了个方向：每帧检查"这一次点击有没有落在按钮上"。
// 命中就用 RaycastAll 找有没有 Button 祖先。一处代码，全部按钮生效，
// 而且新按钮天然被覆盖 —— 不需要任何约定或注册。
//
// 【为什么只认 Button，不认所有 Selectable】
// 手牌也是可点的（点一下选中/出牌），但"出牌"在 S118 已经明确不配音效
// （出牌音会和它造成的伤害音在同一瞬间响，听感重复）。
// 如果这里对所有 Selectable 都响，点手牌就会在出牌前先"嗒"一声，反而更乱。
// 所以只给真正的按钮（主菜单、结束回合、商店、事件选项）响。
//
// 【为什么音量压到 0.45】点击是最频繁的交互，满音量几秒就会烦。
// 它的作用是"确认收到了"，不是"内容"。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class UiClickSfx : MonoBehaviour
{
    private const float ClickVolume = 0.45f;

    /// <summary>同一次按压周期内只响一次（秒）。见 _nextAllowedTime 的注释。</summary>
    private const float RepeatWindow = 0.2f;

    private static readonly List<RaycastResult> Hits = new List<RaycastResult>();

    private static UiClickSfx _instance;

    /// <summary>
    /// 时间锁（S129）。
    /// 【为什么需要】SfxPlayer 的同音冷却只有 45ms，而"按下"到"抬起"通常 100–200ms ——
    /// 如果同一个按钮在 press 和 click 两个时机各触发一次播放，45ms 拦不住，
    /// 听感就是"嗒……嗒"两声。这里把窗口拉到 200ms，覆盖整个按压周期。
    /// 快速连点（<200ms 两次）会被吞掉一次，但 UI 场景里这比"一声变两声"可接受。
    /// </summary>
    private float _nextAllowedTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        // 单例保护：AutoCreate 正常只跑一次，但万一被重复触发，
        // 两个监听器会在同一帧各播一次 —— 听感就是"一下点击两声"。
        if (_instance != null) return;

        GameObject go = new GameObject("[UiClickSfx]");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<UiClickSfx>();
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void Update()
    {
        if (!Input.GetMouseButtonDown(0)) return;

        EventSystem es = EventSystem.current;
        if (es == null) return;

        PointerEventData data = new PointerEventData(es);
        data.position = Input.mousePosition;

        Hits.Clear();
        es.RaycastAll(data, Hits);

        for (int i = 0; i < Hits.Count; i++)
        {
            GameObject hit = Hits[i].gameObject;
            if (hit == null) continue;

            // 点的是按钮上的文字也算 —— 所以往上找祖先
            Button btn = hit.GetComponentInParent<Button>();
            if (btn == null || !btn.IsInteractable()) continue;

            float now = Time.unscaledTime;
            if (now < _nextAllowedTime) return;   // 仍在同一次按压周期里，忽略
            _nextAllowedTime = now + RepeatWindow;

            Debug.Log("[UI点击] t=" + now.ToString("F3") + " 按钮=" + btn.name);
            SfxPlayer.Play(SfxId.Click, ClickVolume);
            return;
        }
    }
}
