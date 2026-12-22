using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace FireGame3D.EditorTools
{
    /// <summary>
    /// One AnimatorController per animated model (Assets/Models/&lt;Cat&gt;/&lt;Asset&gt;/&lt;Asset&gt;.controller),
    /// one state per clip named exactly like the clip. Parameters and transitions of the old 2D
    /// controller (Hit trigger, FuelStage, Colliding ...) are ported onto the new state names.
    /// Rebuilt in place on every run (same asset/GUID, so prefab references survive).
    /// </summary>
    internal static class AnimatorControllerBuilder
    {

        static readonly Dictionary<string, string[]> StateAlias = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "idle", new[] { "sway", "burn", "ember" } },
            { "walk", new[] { "run" } },
            { "die", new[] { "death" } }, { "death", new[] { "die" } },
            { "bite", new[] { "attack" } }, { "attack", new[] { "bite" } },
            { "ember", new[] { "burn" } }, { "small", new[] { "burn", "medium" } },
            { "medium", new[] { "burn" } }, { "roaring", new[] { "burn" } },
        };

        // default state: a looping rest clip first, then (for props without one) "hit" as the
        // render worker asked (ores/stone/dummy rest on hit's last = rest frame)
        static readonly string[] DefaultPriority = { "idle", "sway", "burn", "ember", "play", "hit", "release", "collide" };
        static readonly string[] HoldStates = { "die", "death", "draw", "play", "spawn" };

        public static AnimatorController ControllerFor(ModelEntry e) =>
            e == null ? null : AssetDatabase.LoadAssetAtPath<AnimatorController>(e.ControllerPath);

        public static void BuildAll(C3D.Log log)
        {
            foreach (ModelEntry e in ModelCatalog.All())
            {
                if (!e.HasClips) continue;
                try { Build(e, log); }
                catch (Exception ex) { log.Error($"{e.Key}: {ex.Message}\n{ex.StackTrace}"); }
            }
            AssetDatabase.SaveAssets();
        }

        public static AnimationClip[] ClipsOf(ModelEntry e) =>
            AssetDatabase.LoadAllAssetsAtPath(e.fbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();

        static void Build(ModelEntry e, C3D.Log log)
        {
            AnimationClip[] clips = ClipsOf(e);
            if (clips.Length == 0) { log.Warn($"{e.Key}: no clips imported (run 'Reimport Models' first?)"); return; }

            AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(e.ControllerPath);
            // Rebuilding keeps the parameters, transitions and default state of the CURRENT controller:
            // a snapshot of it is the source that gets ported back after the reset.
            string snapshot = null;
            if (ctrl != null)
            {
                snapshot = e.ControllerPath.Replace(".controller", "_previous.controller");
                AssetDatabase.DeleteAsset(snapshot);
                if (!AssetDatabase.CopyAsset(e.ControllerPath, snapshot)) snapshot = null;
            }
            if (ctrl == null) ctrl = AnimatorController.CreateAnimatorControllerAtPath(e.ControllerPath);
            Reset(ctrl);
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

            var states = new Dictionary<string, AnimatorState>(StringComparer.OrdinalIgnoreCase);
            int i = 0;
            foreach (AnimationClip clip in clips.OrderBy(c => c.name))
            {
                // the player's fist clips are punch_l/_r; PlayerAnimator wants attack_<style>_<hand>
                string name = e.asset == "Player" && clip.name.StartsWith("punch_", StringComparison.Ordinal) ? "attack_" + clip.name : clip.name;
                AnimatorState st = sm.AddState(name, new Vector3(300f, 60f * i++, 0f));
                st.motion = clip;
                st.writeDefaultValues = true;
                states[name] = st;
            }
            // the player's backwards run (PlayerAnimator plays it while aiming against the move direction)
            if (e.asset == "Player" && states.TryGetValue("run", out AnimatorState run))
            {
                AnimatorState back = sm.AddState("run_backwards", new Vector3(600f, 60f, 0f));
                back.motion = run.motion;
                back.speed = -1f;
                back.writeDefaultValues = true;
                states["run_backwards"] = back;
            }

            // ----- previous controller: parameters, transitions, default -----
            AnimatorController legacy = snapshot != null ? AssetDatabase.LoadAssetAtPath<AnimatorController>(snapshot) : null;
            string legacyDefault = null;
            int ported = 0;
            if (legacy != null && legacy.layers.Length > 0)
            {
                foreach (AnimatorControllerParameter p in legacy.parameters)
                    if (!ctrl.parameters.Any(x => x.name == p.name))
                        ctrl.AddParameter(new AnimatorControllerParameter
                        {
                            name = p.name, type = p.type, defaultBool = p.defaultBool,
                            defaultFloat = p.defaultFloat, defaultInt = p.defaultInt,
                        });

                AnimatorStateMachine lsm = legacy.layers[0].stateMachine;
                if (lsm.defaultState != null) legacyDefault = Map(lsm.defaultState.name, states);
                var seen = new HashSet<string>();
                foreach (AnimatorStateTransition t in lsm.anyStateTransitions)
                {
                    string dst = t.destinationState != null ? Map(t.destinationState.name, states) : null;
                    if (dst == null || !seen.Add("*>" + dst + Conds(t))) continue;
                    Copy(t, sm.AddAnyStateTransition(states[dst]));
                    ported++;
                }
                foreach (AnimatorState ls in AllStates(lsm))
                {
                    string src = Map(ls.name, states);
                    if (src == null) continue;
                    foreach (AnimatorStateTransition t in ls.transitions)
                    {
                        if (t.isExit || t.destinationState == null) continue;
                        string dst = Map(t.destinationState.name, states);
                        if (dst == null || (dst == src && !t.canTransitionToSelf)) continue;
                        if (!seen.Add(src + ">" + dst + Conds(t))) continue;
                        Copy(t, states[src].AddTransition(states[dst]));
                        ported++;
                    }
                }
            }

            string def = legacyDefault;
            if (def == null || !IsLoop(states[def]))
            {
                string loopDef = DefaultPriority.FirstOrDefault(n => states.ContainsKey(n) && IsLoop(states[n]));
                if (loopDef != null) def = loopDef;
            }
            if (def == null) def = DefaultPriority.FirstOrDefault(n => states.ContainsKey(n));
            if (def == null) def = states.Keys.OrderBy(k => k).First();
            sm.defaultState = states[def];

            // new states (not in the previous controller): non-looping clips fall back to the looping default when done
            var previousStates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (legacy != null && legacy.layers.Length > 0)
                foreach (AnimatorState ps in AllStates(legacy.layers[0].stateMachine)) previousStates.Add(ps.name);
            int auto = 0;
            if (IsLoop(states[def]) && e.category != "Effects")
                foreach (var kv in states)
                {
                    if (previousStates.Contains(kv.Key)) continue;
                    if (kv.Value == states[def] || IsLoop(kv.Value) || HoldStates.Contains(kv.Key.ToLowerInvariant())) continue;
                    if (kv.Value.transitions.Length > 0) continue;
                    AnimatorStateTransition back = kv.Value.AddTransition(states[def]);
                    back.hasExitTime = true;
                    back.exitTime = 1f;
                    back.hasFixedDuration = true;
                    back.duration = 0.1f;
                    auto++;
                }

            EditorUtility.SetDirty(ctrl);
            log.Count("controllers built");
            log.Info($"{e.ControllerPath}: {states.Count} states, default '{def}', {ctrl.parameters.Length} params, " +
                     $"{ported} transitions kept from the previous controller, {auto} auto-return");
            if (snapshot != null) AssetDatabase.DeleteAsset(snapshot);
        }

        static bool IsLoop(AnimatorState s) => s.motion is AnimationClip c && c.isLooping;

        static string Conds(AnimatorStateTransition t) =>
            string.Join(",", t.conditions.Select(c => c.parameter + (int)c.mode + c.threshold));

        static string Map(string oldName, Dictionary<string, AnimatorState> states)
        {
            string n = ClipNames.StripDirection(oldName);
            if (states.ContainsKey(n)) return states.Keys.First(k => string.Equals(k, n, StringComparison.OrdinalIgnoreCase));
            if (StateAlias.TryGetValue(n, out string[] al))
                foreach (string a in al)
                    if (states.ContainsKey(a)) return states.Keys.First(k => string.Equals(k, a, StringComparison.OrdinalIgnoreCase));
            return null;
        }

        static void Copy(AnimatorStateTransition from, AnimatorStateTransition to)
        {
            to.hasExitTime = from.hasExitTime;
            to.exitTime = from.exitTime;
            to.hasFixedDuration = from.hasFixedDuration;
            to.duration = from.duration;
            to.offset = from.offset;
            to.canTransitionToSelf = from.canTransitionToSelf;
            to.interruptionSource = from.interruptionSource;
            to.orderedInterruption = from.orderedInterruption;
            foreach (AnimatorCondition c in from.conditions) to.AddCondition(c.mode, c.threshold, c.parameter);
        }

        static IEnumerable<AnimatorState> AllStates(AnimatorStateMachine sm)
        {
            foreach (ChildAnimatorState cs in sm.states) yield return cs.state;
            foreach (ChildAnimatorStateMachine sub in sm.stateMachines)
                foreach (AnimatorState s in AllStates(sub.stateMachine)) yield return s;
        }

        static void Reset(AnimatorController ctrl)
        {
            while (ctrl.parameters.Length > 0) ctrl.RemoveParameter(0);
            if (ctrl.layers.Length == 0) ctrl.AddLayer("Base Layer");
            while (ctrl.layers.Length > 1) ctrl.RemoveLayer(ctrl.layers.Length - 1);
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            foreach (AnimatorStateTransition t in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(t);
            foreach (AnimatorTransition t in sm.entryTransitions.ToArray()) sm.RemoveEntryTransition(t);
            foreach (ChildAnimatorStateMachine sub in sm.stateMachines.ToArray()) sm.RemoveStateMachine(sub.stateMachine);
            foreach (ChildAnimatorState cs in sm.states.ToArray()) sm.RemoveState(cs.state);
        }
    }
}
