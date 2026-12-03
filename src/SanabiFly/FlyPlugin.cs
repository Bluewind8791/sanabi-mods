using System;
using BepInEx;
using BepInEx.IL2CPP;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SanabiFly
{
    /// <summary>자유 비행 모드 (F8)</summary>
    [BepInPlugin(Guid, "SANABI Fly", Version)]
    public sealed class FlyPlugin : BasePlugin
    {
        public const string Guid = "local.sanabi.fly";
        public const string Version = "1.0.0";

        internal static ManualLogSource Logger;

        public override void Load()
        {
            Logger = Log;
            FlyMode.Init(Config, new Harmony(Guid));
            AddComponent<FlyDriver>();
            Logger.LogInfo($"SANABI Fly {Version} loaded (toggle: {FlyMode.ToggleKey.Value})");
        }
    }

    /// <summary>단축키 입력 처리 + 오른쪽 위 "FLY ON" 표시</summary>
    public sealed class FlyDriver : MonoBehaviour
    {
        public FlyDriver(IntPtr ptr) : base(ptr) { }

        private GUIStyle _style;

        public void Update()
        {
            try { FlyMode.Tick(); }
            catch (Exception e) { FlyPlugin.Logger.LogError($"[fly] tick error: {e.Message}"); }
        }

        public void OnGUI()
        {
            if (!FlyMode.Active) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
                _style.normal.textColor = Color.white;
            }
            const float w = 220f;
            GUI.Box(new Rect(Screen.width - w - 10f, 10f, w, 40f), $"FLY ON ({FlyMode.ToggleKey.Value})", _style);
        }
    }
}
