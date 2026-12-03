using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.IL2CPP;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SanabiBossAssist
{
    /// <summary>
    /// 보스 체력 감소 + 기절/그로기 시간 증가.
    /// 각 보스 컴포넌트가 처음 초기화되는 메서드(Awake/OnEnable/Start 등)에 Prefix를 걸어
    /// 직렬화된 값을 인스턴스당 한 번만 배율 조정한다.
    /// </summary>
    [BepInPlugin(Guid, "SANABI Boss Assist", Version)]
    public sealed class BossAssistPlugin : BasePlugin
    {
        public const string Guid = "local.sanabi.bossassist";
        public const string Version = "1.0.0";

        internal static ManualLogSource Logger;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> HealthEnabled;
        internal static ConfigEntry<float> HealthMultiplier;
        internal static ConfigEntry<bool> StunEnabled;
        internal static ConfigEntry<float> StunMultiplier;
        internal static ConfigEntry<bool> VerboseLog;
        internal static ConfigEntry<bool> HudEnabled;
        internal static ConfigEntry<KeyCode> HudToggleKey;

        public override void Load()
        {
            Logger = Log;

            Enabled = Config.Bind("General", "Enabled", true, "모드 전체 켜기/끄기");
            VerboseLog = Config.Bind("General", "VerboseLog", false, "값이 바뀔 때마다 BepInEx 로그에 기록 (문제 확인용)");

            HealthEnabled = Config.Bind("BossHealth", "Enabled", true, "보스 체력 감소 켜기/끄기");
            HealthMultiplier = Config.Bind("BossHealth", "Multiplier", 0.5f,
                new ConfigDescription("보스 최대 체력 배율 (0.5 = 절반). 결과는 반올림, 최소 1",
                    new AcceptableValueRange<float>(0.05f, 1f)));

            StunEnabled = Config.Bind("BossStun", "Enabled", true, "보스 기절/그로기 시간 증가 켜기/끄기");
            StunMultiplier = Config.Bind("BossStun", "Multiplier", 2f,
                new ConfigDescription("보스 기절/그로기 시간 배율 (2 = 두 배)",
                    new AcceptableValueRange<float>(1f, 10f)));

            HudEnabled = Config.Bind("Hud", "Enabled", true, "보스 체력 표시 (화면 왼쪽 위)");
            HudToggleKey = Config.Bind("Hud", "ToggleKey", KeyCode.F7, "보스 체력 표시 켜기/끄기 키");

            var harmony = new Harmony(Guid);
            int ok = 0, fail = 0;
            foreach (var group in Rules.All.GroupBy(r => (r.TypeName, r.MethodName)))
            {
                if (Hooks.TryPatch(harmony, Config, group.Key.TypeName, group.Key.MethodName, group.ToList()))
                    ok++;
                else
                    fail++;
            }
            if (Config.Bind("Diagnostics", "MajorDamageLog", false,
                    "최종 보스(Major)의 피격/막기/카운터 호출을 로그에 기록 (문제 확인용)").Value)
                Diagnostics.PatchMajor(harmony);

            AddComponent<BossHud>();

            Logger.LogInfo($"SANABI Boss Assist {Version} loaded: {ok} hooks ok, {fail} failed " +
                           $"(HP x{HealthMultiplier.Value}, stun x{StunMultiplier.Value})");
        }
    }

    internal enum RuleKind { Health, Stun }

    internal sealed class Rule
    {
        public RuleKind Kind;
        public string Boss;        // 설정 파일에 표시되는 이름
        public string TypeName;    // 게임 클래스 이름
        public string MethodName;  // 값을 바꿀 시점 (첫 초기화 메서드)
        public string Field;       // 최대 체력 or 기절 시간 필드
        public string CurrentField;// (체력) 현재 체력 필드 - 최대값 넘지 않게 보정
        public string[] Extras = Array.Empty<string>(); // (체력) HUD/로그에 같이 보여줄 진단용 필드
        public string[] Thresholds = Array.Empty<string>(); // (체력) 체력 기준값(int) - 체력과 같은 배율로 같이 줄임

        public Rule WithThresholds(params string[] fields) { Thresholds = fields; return this; }

        // 런타임 해석 결과
        public int Index;
        public Type ResolvedType;
        public PropertyInfo FieldProp;
        public PropertyInfo CurrentProp;
        public ConfigEntry<bool> Toggle;

        public static Rule Hp(string boss, string type, string method, string max, string cur, params string[] extras) =>
            new Rule { Kind = RuleKind.Health, Boss = boss, TypeName = type, MethodName = method, Field = max, CurrentField = cur, Extras = extras };

        public static Rule Stun(string boss, string type, string method, string field) =>
            new Rule { Kind = RuleKind.Stun, Boss = boss, TypeName = type, MethodName = method, Field = field };
    }

    internal static class Rules
    {
        // 게임 코드(Il2CppDumper dump.cs)에서 확인한 보스별 필드/초기화 메서드
        public static readonly List<Rule> All = new List<Rule>
        {
            // ---- 체력 ----
            Rule.Hp("BigHeli",            "BigHeliHp",          "OnEnable", "maxHP",       "_currentHp"),
            Rule.Hp("CasemateBarrier",    "CasemateBarrier",    "Start",    "maxHp",       "_nowHp"),
            Rule.Hp("Major",              "Major",              "Awake",    "maxHealth",   "nowHealth",
                    "nowState", "additionalCounterPatternHealth", "isCounter", "isChargeDash", "isDamagedDead")
                .WithThresholds("additionalCounterPatternHealth"), // 이 체력 이하에서 카운터 확률 증가 (분노)
            Rule.Hp("Justice",            "Justice",            "Awake",    "maxHealth",   "nowHealth", "nowState"),
            Rule.Hp("HotelBoss_Phase1",   "HotelBoss_Phase1",   "Awake",    "maxHealth",   "nowHealth"),
            Rule.Hp("HotelBoss_Phase2",   "HotelBoss_Phase2",   "Awake",    "maxHealth",   "nowHealth"),
            Rule.Hp("HotelBoss_Phase3",   "HotelBoss_Phase3",   "Awake",    "maxHealth",   "nowHealth"),
            Rule.Hp("WritOfExecution",    "WritOfExecution",    "OnEnable", "maxHealth",   "nowHealth"),
            Rule.Hp("DlcWritOfExecution", "DlcWritOfExecution", "Awake",    "_maxHealth",  "_currentHealth"),
            Rule.Hp("Bulgasal",           "BulgasalCore",       "Awake",    "_maxHealth",  "_currentHealth"),

            // ---- 기절 / 그로기 ----
            Rule.Stun("BigHeli",                  "BigHeli",                  "OnEnable",     "stunTime"),
            Rule.Stun("Justice",                  "Justice",                  "Awake",        "groggyTime"),
            Rule.Stun("Overseer",                 "OverseerBattleMode",       "Start",        "stunTime"),
            Rule.Stun("MajorMace",                "MajorMacePatternNormal1",  "StartPattern", "maceGroggyTime"),
            Rule.Stun("WritOfExecution_Chase",    "WritOfExecution_Chase",    "Start",        "damagedStunTime"),
            Rule.Stun("WritOfExecution_Pattern3", "WritOfExecution_Pattern3", "Activate",     "groggyTime"),
            Rule.Stun("WritOfExecution_Pattern4", "WritOfExecution_Pattern4", "Activate",     "groggyTime"),
            Rule.Stun("WritOfExecution_Pattern6", "WritOfExecution_Pattern6", "Activate",     "groggyTime"),
        };
    }

    internal static class Hooks
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // (패치된 메서드) -> 해당 메서드에서 적용할 규칙들
        private static readonly Dictionary<MethodBase, List<Rule>> RulesByMethod = new Dictionary<MethodBase, List<Rule>>();
        // 이미 적용한 (인스턴스, 규칙) 조합
        private static readonly HashSet<long> Applied = new HashSet<long>();

        private static Assembly _gameAssembly;

        private static Type FindGameType(string name)
        {
            // 플러그인 Load 시점에는 Assembly-CSharp(unhollowed)가 아직 로드되지 않았을 수 있다
            _gameAssembly ??= AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp")
                ?? Assembly.Load("Assembly-CSharp");
            if (_gameAssembly == null) return null;
            Type[] types;
            try { types = _gameAssembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            return types.FirstOrDefault(t => t.Name == name && !t.IsNested);
        }

        public static bool TryPatch(Harmony harmony, ConfigFile config, string typeName, string methodName, List<Rule> rules)
        {
            var log = BossAssistPlugin.Logger;
            var type = FindGameType(typeName);
            if (type == null)
            {
                log.LogWarning($"[skip] type not found: {typeName}");
                return false;
            }

            var method = AccessTools.Method(type, methodName);
            if (method == null || method.DeclaringType != type)
            {
                log.LogWarning($"[skip] method not found: {typeName}.{methodName}");
                return false;
            }

            var usable = new List<Rule>();
            foreach (var r in rules)
            {
                r.Index = Rules.All.IndexOf(r);
                r.ResolvedType = type;
                r.FieldProp = type.GetProperty(r.Field, Inst);
                if (r.CurrentField != null) r.CurrentProp = type.GetProperty(r.CurrentField, Inst);

                var expected = r.Kind == RuleKind.Health ? typeof(int) : typeof(float);
                if (r.FieldProp == null || r.FieldProp.PropertyType != expected ||
                    (r.CurrentField != null && (r.CurrentProp == null || r.CurrentProp.PropertyType != typeof(int))))
                {
                    log.LogWarning($"[skip] field not found/mismatched: {typeName}.{r.Field}/{r.CurrentField}");
                    continue;
                }

                var section = r.Kind == RuleKind.Health ? "BossHealth.Targets" : "BossStun.Targets";
                r.Toggle = config.Bind(section, r.Boss, true, $"{typeName}.{r.Field} 적용 여부");
                usable.Add(r);
            }
            if (usable.Count == 0) return false;

            try
            {
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(Hooks), nameof(Prefix)),
                    postfix: new HarmonyMethod(typeof(Hooks), nameof(Postfix)));
            }
            catch (Exception e)
            {
                log.LogError($"[fail] patch {typeName}.{methodName}: {e}");
                return false;
            }

            RulesByMethod[method] = usable;
            log.LogInfo($"[hook] {typeName}.{methodName} -> {string.Join(", ", usable.Select(u => $"{u.Kind}:{u.Field}"))}");
            return true;
        }

        internal static object AsTyped(Component inst, Type type)
        {
            if (type.IsInstanceOfType(inst)) return inst;
            return Activator.CreateInstance(type, inst.Pointer);
        }

        public static void Prefix(Component __instance, MethodBase __originalMethod)
        {
            if (__instance == null) return;
            if (!RulesByMethod.TryGetValue(__originalMethod, out var rules)) return;

            try
            {
                int id = __instance.GetInstanceID();

                // HUD 추적 등록 (배율 적용 여부와 무관하게 항상)
                foreach (var r in rules)
                    if (r.Kind == RuleKind.Health)
                        BossTracker.Register(r, __instance, AsTyped(__instance, r.ResolvedType), id);

                if (!BossAssistPlugin.Enabled.Value) return;

                foreach (var r in rules)
                {
                    bool on = r.Kind == RuleKind.Health ? BossAssistPlugin.HealthEnabled.Value : BossAssistPlugin.StunEnabled.Value;
                    if (!on || !r.Toggle.Value) continue;
                    if (!Applied.Add(((long)id << 8) | (uint)r.Index)) continue;

                    var obj = AsTyped(__instance, r.ResolvedType);
                    if (r.Kind == RuleKind.Health)
                    {
                        int before = (int)r.FieldProp.GetValue(obj);
                        int after = Math.Max(1, (int)Math.Round(before * BossAssistPlugin.HealthMultiplier.Value));
                        r.FieldProp.SetValue(obj, after);
                        Clamp(r, obj);
                        Verbose($"[HP] {r.TypeName}#{id} {r.Field}: {before} -> {after}");
                        ScaleThresholds(r, obj, id, after);
                    }
                    else
                    {
                        float before = (float)r.FieldProp.GetValue(obj);
                        float after = before * BossAssistPlugin.StunMultiplier.Value;
                        r.FieldProp.SetValue(obj, after);
                        Verbose($"[Stun] {r.TypeName}#{id} {r.Field}: {before:0.###} -> {after:0.###}");
                    }
                }
            }
            catch (Exception e)
            {
                BossAssistPlugin.Logger.LogError($"Prefix error on {__originalMethod?.DeclaringType?.Name}.{__originalMethod?.Name}: {e}");
            }
        }

        // 초기화 메서드가 현재 체력을 (원래) 최대 체력으로 세팅했을 수 있으므로 끝난 뒤 다시 보정
        public static void Postfix(Component __instance, MethodBase __originalMethod)
        {
            if (!BossAssistPlugin.Enabled.Value || __instance == null) return;
            if (!RulesByMethod.TryGetValue(__originalMethod, out var rules)) return;

            try
            {
                int id = __instance.GetInstanceID();
                foreach (var r in rules)
                {
                    if (r.Kind != RuleKind.Health) continue;
                    if (!Applied.Contains(((long)id << 8) | (uint)r.Index)) continue;
                    Clamp(r, AsTyped(__instance, r.ResolvedType));
                }
            }
            catch (Exception e)
            {
                BossAssistPlugin.Logger.LogError($"Postfix error on {__originalMethod?.DeclaringType?.Name}.{__originalMethod?.Name}: {e}");
            }
        }

        // 체력 기준값: 내림 + 새 최대 체력보다 작게 (처음부터 분노 상태가 되지 않도록)
        private static void ScaleThresholds(Rule r, object obj, int id, int newMax)
        {
            foreach (var name in r.Thresholds)
            {
                var p = r.ResolvedType.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p == null || p.PropertyType != typeof(int))
                {
                    BossAssistPlugin.Logger.LogWarning($"[skip] threshold not found: {r.TypeName}.{name}");
                    continue;
                }
                int before = (int)p.GetValue(obj);
                if (before <= 0) continue;
                int after = Math.Min((int)Math.Floor(before * BossAssistPlugin.HealthMultiplier.Value), newMax - 1);
                after = Math.Max(0, after);
                p.SetValue(obj, after);
                Verbose($"[HP] {r.TypeName}#{id} {name}: {before} -> {after}");
            }
        }

        private static void Clamp(Rule r, object obj)
        {
            int max = (int)r.FieldProp.GetValue(obj);
            int cur = (int)r.CurrentProp.GetValue(obj);
            if (cur > max)
            {
                r.CurrentProp.SetValue(obj, max);
                Verbose($"[HP] {r.TypeName} {r.CurrentField}: {cur} -> {max}");
            }
        }

        internal static void Verbose(string msg)
        {
            if (BossAssistPlugin.VerboseLog.Value) BossAssistPlugin.Logger.LogInfo(msg);
        }
    }

    /// <summary>최종 보스(Major)가 왜 피해를 안 받는지 보기 위한 호출 로그</summary>
    internal static class Diagnostics
    {
        private static readonly string[] CallLogMethods =
        {
            "OnChargeDash", "StartBlockingPattern", "StartCounterPattern", "StartCounter", "EndCounter",
            "StartDamagedKnockbackPattern", "StartChargeDashKnockback", "StartChargeDashDead", "ChargeDashDead",
            "OnHoldWindingStart", "OnHoldWindingAimingStart",
        };

        private static PropertyInfo _nowHealth, _nowState;

        public static void PatchMajor(Harmony harmony)
        {
            var log = BossAssistPlugin.Logger;
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .First(a => a.GetName().Name == "Assembly-CSharp")
                .GetTypes().FirstOrDefault(t => t.Name == "Major" && !t.IsNested);
            if (type == null) { log.LogWarning("[diag] Major type not found"); return; }

            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            _nowHealth = type.GetProperty("nowHealth");
            _nowState = type.GetProperty("nowState");

            foreach (var m in type.GetMethods(all).Where(m => m.Name == "TakeDamage"))
            {
                try
                {
                    harmony.Patch(m,
                        prefix: new HarmonyMethod(typeof(Diagnostics), nameof(TakeDamagePrefix)),
                        postfix: new HarmonyMethod(typeof(Diagnostics), nameof(TakeDamagePostfix)));
                    log.LogInfo($"[diag] hooked Major.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})");
                }
                catch (Exception e) { log.LogError($"[diag] patch TakeDamage failed: {e.Message}"); }
            }

            foreach (var name in CallLogMethods)
            {
                foreach (var m in type.GetMethods(all).Where(m => m.Name == name))
                {
                    try
                    {
                        harmony.Patch(m, prefix: new HarmonyMethod(typeof(Diagnostics), nameof(CallPrefix)));
                    }
                    catch (Exception e) { log.LogError($"[diag] patch {name} failed: {e.Message}"); }
                }
            }
            log.LogInfo("[diag] Major call logging enabled");
        }

        private static string State(Component inst)
        {
            try
            {
                var obj = Hooks.AsTyped(inst, _nowHealth.DeclaringType);
                return $"hp={_nowHealth.GetValue(obj)} state={_nowState?.GetValue(obj)}";
            }
            catch { return "?"; }
        }

        public static void TakeDamagePrefix(Component __instance, object[] __args, out string __state)
        {
            __state = State(__instance);
        }

        public static void TakeDamagePostfix(Component __instance, object[] __args, string __state)
        {
            try
            {
                // (AttackType attackType, Vector2 attackPoint, int damage, out bool isBlocked)
                var args = string.Join(", ", __args.Select(a => a?.ToString() ?? "null"));
                BossAssistPlugin.Logger.LogInfo($"[diag] Major.TakeDamage({args})  before[{__state}] after[{State(__instance)}]");
            }
            catch (Exception e) { BossAssistPlugin.Logger.LogError($"[diag] TakeDamage log error: {e.Message}"); }
        }

        public static void CallPrefix(Component __instance, MethodBase __originalMethod)
        {
            BossAssistPlugin.Logger.LogInfo($"[diag] Major.{__originalMethod.Name}()  [{State(__instance)}]");
        }
    }

    /// <summary>체력 규칙이 걸린 보스 인스턴스 목록 + 상태 변화 로그</summary>
    internal static class BossTracker
    {
        internal sealed class Entry
        {
            public Rule Rule;
            public Component Comp;
            public object Obj;
            public int Id;
            public PropertyInfo[] ExtraProps;
            public string LastSnapshot;
        }

        public static readonly List<Entry> Entries = new List<Entry>();

        public static void Register(Rule r, Component comp, object obj, int id)
        {
            foreach (var e in Entries)
                if (e.Id == id && e.Rule == r) return;

            var props = r.Extras
                .Select(n => r.ResolvedType.GetProperty(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                .Where(p => p != null)
                .ToArray();
            Entries.Add(new Entry { Rule = r, Comp = comp, Obj = obj, Id = id, ExtraProps = props });
        }

        /// <summary>활성 보스들의 표시용 문자열. 변화가 있으면 로그에도 남긴다.</summary>
        public static List<string> Poll()
        {
            var lines = new List<string>();
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                var e = Entries[i];
                string line;
                try
                {
                    if (!e.Comp.gameObject.activeInHierarchy) continue;
                    int cur = (int)e.Rule.CurrentProp.GetValue(e.Obj);
                    int max = (int)e.Rule.FieldProp.GetValue(e.Obj);
                    var extras = string.Join("  ", e.ExtraProps.Select(p => $"{p.Name}={p.GetValue(e.Obj)}"));
                    line = $"{e.Rule.Boss}  HP {cur} / {max}" + (extras.Length > 0 ? "\n    " + extras : "");
                }
                catch
                {
                    // 파괴된 오브젝트
                    Entries.RemoveAt(i);
                    continue;
                }

                if (line != e.LastSnapshot)
                {
                    e.LastSnapshot = line;
                    Hooks.Verbose($"[Watch] {e.Rule.TypeName}#{e.Id} {line.Replace("\n    ", " | ")}");
                }
                lines.Add(line);
            }
            return lines;
        }
    }

    /// <summary>화면 왼쪽 위에 보스 체력 표시</summary>
    public sealed class BossHud : MonoBehaviour
    {
        public BossHud(IntPtr ptr) : base(ptr) { }

        private float _nextPoll;
        private string _text = "";
        private int _lineCount;
        private GUIStyle _style;

        public void Update()
        {
            try
            {
                if (Input.GetKeyDown(BossAssistPlugin.HudToggleKey.Value))
                    BossAssistPlugin.HudEnabled.Value = !BossAssistPlugin.HudEnabled.Value;

                if (Time.unscaledTime < _nextPoll) return;
                _nextPoll = Time.unscaledTime + 0.1f;

                var lines = BossTracker.Poll();
                _text = string.Join("\n", lines);
                _lineCount = lines.Sum(l => l.Count(c => c == '\n') + 1);
            }
            catch (Exception e)
            {
                BossAssistPlugin.Logger.LogError($"HUD update error: {e}");
                _nextPoll = Time.unscaledTime + 5f;
            }
        }

        public void OnGUI()
        {
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.UpperLeft };
                _style.normal.textColor = Color.white;
            }

            const float y = 10f; // 왼쪽 위 (비행 모드 표시는 오른쪽 위)

            if (!BossAssistPlugin.HudEnabled.Value || _text.Length == 0) return;
            float h = 16f + _lineCount * 28f;
            GUI.Box(new Rect(10f, y, 620f, h), _text, _style);
        }
    }
}
