using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Stock science flows rerouted into the mod. Needs HarmonyKSP (BackgroundResourceProcessing requires it anyway);
	/// without it <see cref="Install"/> logs and the stock behaviour stays.
	///  - transmitting data (result dialog "Transmit", containers, other mods) puts it on the vessel's drives, where the
	///    "Autosend new files" setting decides whether it goes out through the mod's transmission;
	///  - "Keep" in an experiment's result dialog puts the result on a drive;
	///  - the stock laboratory no longer analyses data (no "Lab" button): the mod's laboratory does that.
	/// Left alone: the stock lab's other functions, vessels without a drive, data of Station Science parts.
	/// </summary>
	public static class StockHooks
	{
		[MethodImpl(MethodImplOptions.NoInlining)]
		public static void Install()
		{
			var h = new Harmony("longscience.stockhooks");
			Patch(h, AccessTools.Method(typeof(ModuleDataTransmitter), "TransmitData", new[] { typeof(List<ScienceData>) }), nameof(TransmitPrefix), true);
			Patch(h, AccessTools.Method(typeof(ModuleDataTransmitter), "TransmitData", new[] { typeof(List<ScienceData>), typeof(Callback) }), nameof(TransmitPrefix), true);
			Patch(h, AccessTools.Method(typeof(ModuleScienceExperiment), "keepData", new[] { typeof(ScienceData) }), nameof(KeepPrefix), true);
			Patch(h, AccessTools.Method(typeof(ModuleScienceLab), "ProcessData"), nameof(ProcessPrefix), true);
			Patch(h, AccessTools.PropertyGetter(typeof(ScienceLabSearch), "NextLabForDataFound"), nameof(NoLabPostfix), false);
			Patch(h, AccessTools.PropertyGetter(typeof(ScienceLabSearch), "HasAnyLabs"), nameof(NoLabPostfix), false);
		}

		static void Patch(Harmony h, MethodBase original, string handler, bool prefix)
		{
			if (original == null) { Debug.LogWarning("[RealisticScience] stock hook " + handler + ": target method not found"); return; }
			try
			{
				var hm = new HarmonyMethod(typeof(StockHooks).GetMethod(handler, BindingFlags.Static | BindingFlags.NonPublic));
				if (prefix) h.Patch(original, prefix: hm); else h.Patch(original, postfix: hm);
				Debug.Log($"[RealisticScience] stock hook {handler} on {original.DeclaringType.Name}.{original.Name} installed");
			}
			catch (Exception e)
			{
				Debug.LogWarning($"[RealisticScience] stock hook {handler} failed: {e.Message}");
			}
		}

		// Station Science (and other mods) run their own flows; anything that is not clearly ours stays stock
		static bool Ours(Vessel v) =>
			v != null && v.loaded && HighLogic.LoadedSceneIsFlight && RealisticDrive.On(v).Any();

		static bool Foreign(Vessel v, ScienceData d)
		{
			if (d.subjectID.StartsWith("ROCScience", StringComparison.Ordinal)) return true;
			Part source = v.parts.Find(p => p.flightID == d.container);
			return source != null && source.Modules.Contains("StationScienceModule");
		}

		// ModuleDataTransmitter.TransmitData(List<ScienceData> [, Callback])
		static bool TransmitPrefix(ModuleDataTransmitter __instance, object[] __args)
		{
			try
			{
				var list = __args[0] as List<ScienceData>;
				Vessel v = __instance.vessel;
				if (list == null || !Ours(v)) return true;

				var rest = new List<ScienceData>();
				int stored = 0;
				foreach (ScienceData d in list)
				{
					Part source = v.parts.Find(p => p.flightID == d.container);
					if (!Foreign(v, d) && StockData.Store(v, d, source, false)) stored++;
					else rest.Add(d);
				}
				if (stored == 0) return true;

				RealisticExperiment.Msg((Loc.Ru ? $"Результаты ({stored}) сохранены на борту: {v.vesselName}" : $"{stored} result(s) saved to the storage of {v.vesselName}"));
				list.Clear();
				list.AddRange(rest);
				return rest.Count > 0; // what could not be stored is transmitted the stock way
			}
			catch (Exception e)
			{
				Debug.LogException(e);
				return true;
			}
		}

		// ModuleScienceExperiment.keepData(ScienceData): the result dialog's "Keep"
		static bool KeepPrefix(ModuleScienceExperiment __instance, object[] __args)
		{
			try
			{
				var d = __args[0] as ScienceData;
				Vessel v = __instance.vessel;
				if (d == null || !Ours(v) || Foreign(v, d)) return true;
				if (!StockData.Store(v, d, __instance.part, false)) return true;

				// the same ending as after a transmission: the module is free again, the result lives on the drive
				if (!__instance.rerunnable) Call(__instance, "SetInoperable");
				Call(__instance, "endExperiment", d);
				if (__instance.useCooldown) __instance.cooldownToGo = __instance.cooldownTimer;
				RealisticExperiment.Msg((Loc.Ru ? $"{d.title}: сохранено на борту — {v.vesselName}" : $"{d.title}: saved to the storage of {v.vesselName}"));
				return false;
			}
			catch (Exception e)
			{
				Debug.LogException(e);
				return true;
			}
		}

		static void Call(object target, string method, params object[] args)
		{
			MethodInfo m = AccessTools.Method(target.GetType(), method);
			if (m == null) throw new MissingMethodException(target.GetType().Name, method);
			m.Invoke(target, args);
		}

		// ModuleScienceLab.ProcessData: no stock analysis; callers start the returned coroutine, so give them an empty one
		static bool ProcessPrefix(ModuleScienceLab __instance, ref IEnumerator __result)
		{
			if (__instance.part == null || __instance.part.Modules.Contains("StationScienceModule")) return true;
			__result = Nothing();
			return false;
		}

		static IEnumerator Nothing() { yield break; }

		// ScienceLabSearch.NextLabForDataFound / HasAnyLabs: dialogs show no "Lab" option
		static void NoLabPostfix(ref bool __result) => __result = false;
	}
}
