using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Scene-independent hooks:
	/// - recovered vessel: whatever is still on its drives is worth its remaining science;
	/// - kerbal boards a vessel: the kerbal's drive contents move to drives of the vessel.
	/// The handlers are instance methods: KSP's EventData cannot take static delegates.
	/// </summary>
	[KSPAddon(KSPAddon.Startup.MainMenu, true)]
	public class RecoveryHook : MonoBehaviour
	{
		// KSP gives every addon its own GameObject, and "once" does not keep it across scenes: without this the
		// component is destroyed on the first scene change and OnDestroy unhooks the handlers.
		void Awake() => DontDestroyOnLoad(gameObject);

		void Start()
		{
			GameEvents.onVesselRecovered.Add(OnRecovered);
			GameEvents.onCrewBoardVessel.Add(OnBoard);
			GameEvents.onVesselWillDestroy.Add(OnWillDestroy);
			Debug.Log("[RealisticScience] recovery / boarding hooks registered");
			try { StockHooks.Install(); }
			catch (Exception e) { Debug.LogWarning("[RealisticScience] stock hooks not installed (HarmonyKSP missing?): " + e.Message); }
		}

		void OnDestroy()
		{
			GameEvents.onVesselRecovered.Remove(OnRecovered);
			GameEvents.onCrewBoardVessel.Remove(OnBoard);
			GameEvents.onVesselWillDestroy.Remove(OnWillDestroy);
		}

		void OnRecovered(ProtoVessel pv, bool quick)
		{
			if (ResearchAndDevelopment.Instance == null) return;

			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
			foreach (ProtoPartModuleSnapshot m in p.modules)
			{
				if (m.moduleName != nameof(RealisticDrive)) continue;
				foreach (ConfigNode n in m.moduleValues.GetNodes("FILE")) Credit(n, pv);
				foreach (ConfigNode n in m.moduleValues.GetNodes("SAMPLE")) Credit(n, pv);
			}
		}

		static void Credit(ConfigNode n, ProtoVessel pv)
		{
			double science = 0;
			n.TryGetValue("science", ref science);
			if (science > 0)
				ScienceCredit.Add(n.GetValue("subject"), science, pv, n.GetValue("title"), true, 0);
		}

		void OnBoard(GameEvents.FromToAction<Part, Part> action)
		{
			Vessel from = action.from?.vessel, to = action.to?.vessel;
			Debug.Log($"[RealisticScience] boarding: {from?.vesselName} -> {to?.vesselName}");
			if (from == null || to == null) return;
			Transfer(from, to, action.to);
		}

		// The kerbal's vessel is destroyed right after boarding, with the active vessel already switched to the one
		// boarded. If the boarding event did not move the data (it is cleared once moved), do it now.
		void OnWillDestroy(Vessel v)
		{
			if (v == null || !v.isEVA) return;
			Vessel to = FlightGlobals.ActiveVessel;
			if (to == null || to == v || !to.loaded) return;
			if (Vector3d.Distance(v.GetWorldPos3D(), to.GetWorldPos3D()) > 100) return;
			Transfer(v, to, null);
		}

		/// <summary>
		/// Moves everything on the drives of `from` to the drives of `to`, the part `home` first. What does not fit
		/// is forced onto the first drive: the data exists, throwing it away with the kerbal would lose it silently.
		/// </summary>
		static void Transfer(Vessel from, Vessel to, Part home)
		{
			List<RealisticDrive> sources = RealisticDrive.On(from).Where(d => d.files.Count > 0 || d.samples.Count > 0).ToList();
			if (sources.Count == 0) return;

			List<RealisticDrive> targets = RealisticDrive.On(to).ToList();
			if (targets.Count == 0)
			{
				Debug.LogWarning($"[RealisticScience] {to.vesselName} has no storage, {from.vesselName} keeps its data");
				return;
			}
			RealisticDrive first = home != null ? home.FindModuleImplementing<RealisticDrive>() : null;
			if (first != null) { targets.Remove(first); targets.Insert(0, first); }

			int files = 0, samples = 0;
			double mb = 0;
			foreach (RealisticDrive src in sources)
			{
				foreach (DataFile f in src.files.ToArray())
				{
					foreach (RealisticDrive d in targets)
					{
						double stored = d.AddFile(f.subject, f.title, f.size, f.science);
						if (stored <= 0) continue;
						mb += stored;
						f.science *= 1 - stored / f.size;
						f.size -= stored;
						if (f.size <= 1e-9) break;
					}
					if (f.size > 1e-9)
					{
						targets[0].AddFile(f.subject, f.title, f.size, f.science, true);
						mb += f.size;
					}
					files++;
				}
				foreach (DataSample s in src.samples.ToArray())
				{
					if (!targets.Any(d => d.AddSample(s.subject, s.title, s.size, s.science) > 0))
						targets[0].AddSample(s.subject, s.title, s.size, s.science, true);
					samples++;
				}
				src.files.Clear();
				src.samples.Clear();
			}

			string what = (files > 0 ? files + Loc.T(" file(s), ") + Fmt.Size(mb) : "") + (files > 0 && samples > 0 ? Loc.T(" and ") : "")
				+ (samples > 0 ? samples + Loc.T(" sample(s)") : "");
			Debug.Log($"[RealisticScience] {from.vesselName}: {what} moved to {to.vesselName}");
			RealisticExperiment.Msg((Loc.Ru ? $"{from.vesselName}: {what} перенесено в хранилище корабля {to.vesselName}" : $"{from.vesselName}: {what} moved to the storage of {to.vesselName}"));
		}
	}
}
