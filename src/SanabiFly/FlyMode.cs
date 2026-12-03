using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace SanabiFly
{
    /// <summary>
    /// 자유 비행: 켜져 있는 동안 중력 0, 위/아래 입력으로 높이 조절, 입력이 없으면 공중에 멈춤.
    /// 좌우 이동은 게임 원래 이동 로직(충돌 포함)을 그대로 사용한다.
    /// </summary>
    internal static class FlyMode
    {
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<KeyCode> ToggleKey;
        internal static ConfigEntry<float> VerticalSpeed;

        internal static bool Active;

        // 플레이어 인스턴스별 원래 중력값 (끌 때 복원)
        private static readonly Dictionary<int, float> SavedGravity = new Dictionary<int, float>();

        public static void Init(ConfigFile config, Harmony harmony)
        {
            Enabled = config.Bind("Fly", "Enabled", true, "자유 비행 기능 사용 여부 (켜도 단축키를 눌러야 비행 시작)");
            ToggleKey = config.Bind("Fly", "ToggleKey", KeyCode.F8, "비행 켜기/끄기 키");
            VerticalSpeed = config.Bind("Fly", "VerticalSpeed", 10f,
                new ConfigDescription("위/아래 이동 속도", new AcceptableValueRange<float>(1f, 40f)));

            var log = FlyPlugin.Logger;
            try
            {
                var prefix = new HarmonyMethod(typeof(FlyMode), nameof(UpdatePrefix));
                var postfix = new HarmonyMethod(typeof(FlyMode), nameof(UpdatePostfix));
                harmony.Patch(AccessTools.Method(typeof(global::Player), "Update"), prefix: prefix, postfix: postfix);
                harmony.Patch(AccessTools.Method(typeof(DlcPlayer), "Update"), prefix: prefix, postfix: postfix);
                harmony.Patch(AccessTools.PropertyGetter(typeof(PlayerBase), "Gravity"),
                    postfix: new HarmonyMethod(typeof(FlyMode), nameof(GravityPostfix)));
                log.LogInfo($"[fly] ready (toggle: {ToggleKey.Value})");
            }
            catch (Exception e)
            {
                log.LogError($"[fly] patch failed: {e}");
            }
        }

        /// <summary>FlyDriver.Update 에서 매 프레임 호출</summary>
        public static void Tick()
        {
            if (!Enabled.Value) { if (Active) SetActive(false); return; }
            if (Input.GetKeyDown(ToggleKey.Value)) SetActive(!Active);
        }

        private static void SetActive(bool on)
        {
            Active = on;
            FlyPlugin.Logger.LogInfo($"[fly] {(on ? "ON" : "OFF")}");
            if (!on) RestoreGravity();
        }

        private static void RestoreGravity()
        {
            try
            {
                var p = PlayerBase.Instance;
                if (p != null && SavedGravity.TryGetValue(p.GetInstanceID(), out var g))
                    p._gravity = g;
            }
            catch (Exception e)
            {
                FlyPlugin.Logger.LogError($"[fly] restore gravity error: {e.Message}");
            }
            SavedGravity.Clear();
        }

        private static float VerticalInput(PlayerBase p)
        {
            // 게임 입력 매핑(키보드/패드) 우선, 없으면 W/S·방향키
            int y = p._directionalInput.y;
            if (y != 0) return Math.Sign(y);
            float v = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
            return v;
        }

        private static void Apply(PlayerBase p)
        {
            if (!Active || p == null) return;
            try
            {
                if (p.IsDead || p.IsIgnoreAllInput) return; // 사망/컷신 중에는 손대지 않음

                int id = p.GetInstanceID();
                if (!SavedGravity.ContainsKey(id)) SavedGravity[id] = p._gravity;
                p._gravity = 0f;

                var v = p._velocity;
                v.y = VerticalInput(p) * VerticalSpeed.Value;
                p._velocity = v;
            }
            catch (Exception e)
            {
                FlyPlugin.Logger.LogError($"[fly] apply error: {e.Message}");
                Active = false;
            }
        }

        public static void UpdatePrefix(PlayerBase __instance) => Apply(__instance);
        public static void UpdatePostfix(PlayerBase __instance) => Apply(__instance);

        public static void GravityPostfix(ref float __result)
        {
            if (Active) __result = 0f;
        }
    }
}
