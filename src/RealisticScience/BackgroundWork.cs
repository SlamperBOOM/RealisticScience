using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Experiments and laboratories of vessels that are not loaded, worked out on the saved module values (proto
	/// vessel), so the data really lands in the vessel's FILE / SAMPLE nodes while time passes: the Vessels tab shows
	/// it, <see cref="BackgroundTransmitter"/> can send it, and nothing piles up for the moment of loading.
	///
	/// BackgroundResourceProcessing (BRP) is only asked for the resource side: its converters for RealisticExperiment and
	/// RealisticLab (BRP.cfg) drain EC and extra resources, and the converter's Rate tells how much of the demand was met.
	/// What was running is saved by the modules (bgActive, set in flight just before unloading). Without BRP the
	/// work simply runs at full rate.
	/// The conditions that depend on the position (situation, altitude, light, shadow) are re-checked for every pass at a
	/// few points of the vessel's path since the last pass (<see cref="Samples"/>), and the data goes to the subject of
	/// the point it was written at. What cannot change on rails (crew, orbit shape) is that of the moment of unloading.
	/// shortcut: BRP drains EC while the experiment is allowed to run at all, also on the part of the orbit where the
	/// conditions are not met; the sampled path is the vessel's own orbit (SOI changes between passes are ignored).
	/// </summary>
	public static class BackgroundWork
	{
		/// <summary>installed experiments of a part: proto module + prefab module carrying the tuning, matched by order</summary>
		public static List<KeyValuePair<ProtoPartModuleSnapshot, RealisticExperiment>> Installed(ProtoPartSnapshot p)
		{
			var result = new List<KeyValuePair<ProtoPartModuleSnapshot, RealisticExperiment>>();
			Part prefab = p.partInfo != null ? p.partInfo.partPrefab : null;
			if (prefab == null) return result;

			List<RealisticExperiment> defs = prefab.FindModulesImplementing<RealisticExperiment>();
			List<RealisticConfigure> cfgs = prefab.FindModulesImplementing<RealisticConfigure>();

			var picked = new HashSet<string>();
			int ci = 0;
			foreach (ProtoPartModuleSnapshot m in p.modules)
			{
				if (m.moduleName != nameof(RealisticConfigure) || ci >= cfgs.Count) continue;
				RealisticConfigure def = cfgs[ci++];
				string slot0 = string.Empty, slot1 = string.Empty;
				m.moduleValues.TryGetValue("slot0", ref slot0);
				m.moduleValues.TryGetValue("slot1", ref slot1);
				picked.Add(def.configureId + "/" + slot0);
				if (def.slots > 1) picked.Add(def.configureId + "/" + slot1);
			}

			int ei = 0;
			foreach (ProtoPartModuleSnapshot m in p.modules)
			{
				if (m.moduleName != nameof(RealisticExperiment)) continue;
				RealisticExperiment def = ei < defs.Count ? defs[ei] : null;
				ei++;
				if (def == null || def.experimentID.Length == 0) continue;
				if (def.configureId.Length > 0 && !picked.Contains(def.configureId + "/" + def.experimentID)) continue;
				result.Add(new KeyValuePair<ProtoPartModuleSnapshot, RealisticExperiment>(m, def));
			}
			return result;
		}

		class Drive
		{
			public ProtoPartModuleSnapshot module;
			public RealisticDrive def;
			public bool autoSend;
			public double Used => Files.Sum(f => Num(f, "size"));
			public List<ConfigNode> Files => module.moduleValues.GetNodes("FILE").ToList();
			public List<ConfigNode> Samples => module.moduleValues.GetNodes("SAMPLE").ToList();
			public double Free => Math.Max(def.Capacity - Used, 0);
			public int FreeSlots => def.SlotCapacity == int.MaxValue ? int.MaxValue : def.SlotCapacity - Samples.Count;
		}

		static double Num(ConfigNode n, string key)
		{
			double v = 0;
			n.TryGetValue(key, ref v);
			return v;
		}

		static bool Flag(ProtoPartModuleSnapshot m, string key)
		{
			bool v = false;
			m.moduleValues.TryGetValue(key, ref v);
			return v;
		}

		// a vessel saved before bgActive was written: what was running is taken as active
		static bool Active(ProtoPartModuleSnapshot m)
		{
			bool v = false;
			return m.moduleValues.TryGetValue("bgActive", ref v) ? v : Flag(m, "running");
		}

		static double produced, analysed;                   // this pass, for the log
		static readonly Dictionary<Guid, float> lastReport = new Dictionary<Guid, float>();

		static List<Drive> Drives(ProtoVessel pv)
		{
			var list = new List<Drive>();
			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
			{
				Part prefab = p.partInfo != null ? p.partInfo.partPrefab : null;
				if (prefab == null) continue;
				List<RealisticDrive> defs = prefab.FindModulesImplementing<RealisticDrive>();
				int i = 0;
				foreach (ProtoPartModuleSnapshot m in p.modules)
					if (m.moduleName == nameof(RealisticDrive) && i < defs.Count)
						list.Add(new Drive { module = m, def = defs[i++], autoSend = Flag(m, "autoSend") });
			}
			return list;
		}

		// ------------------------------------------------------------------ entry point

		/// <param name="getRates">module persistentId -> share of the demand BRP could serve; null = no BRP, full rate</param>
		public static void Run(ProtoVessel pv, Func<Dictionary<uint, double>> getRates, double dt)
		{
			List<Drive> drives = null;
			Dictionary<uint, double> rates = null;
			List<Sample> samples = null;
			bool ratesRead = false;
			produced = analysed = 0;

			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
			{
				bool experiments = false, labs = false;
				foreach (ProtoPartModuleSnapshot m in p.modules)
				{
					if (m.moduleName == nameof(RealisticExperiment)) experiments |= Active(m);
					else if (m.moduleName == nameof(RealisticLab)) labs |= Active(m);
				}
				if (!experiments && !labs) continue;

				drives = drives ?? Drives(pv);
				if (drives.Count == 0) return;
				if (!ratesRead) { ratesRead = true; rates = getRates(); }
				if (experiments)
					foreach (var kv in Installed(p))
					{
						if (!Flag(kv.Key, "running") || !Active(kv.Key)) continue;
						samples = samples ?? Samples(pv, dt);
						if (samples == null) break;

						// the time spent where each subject is reachable, as a share of the pass
						var shares = new Dictionary<string, double>();
						foreach (Sample s in samples)
						{
							string id = kv.Value.SubjectAt(s);
							if (id != null) shares[id] = (shares.TryGetValue(id, out double was) ? was : 0) + 1.0 / samples.Count;
						}
						bool finished = shares.Count > 0; // every subject along the path is complete
						foreach (var share in shares)
							finished &= Produce(drives, kv.Key, kv.Value, share.Key, Rate(rates, kv.Key), dt * share.Value);
						kv.Key.moduleValues.SetValue("subjectDone", finished, true);
					}
				if (labs) Analyse(pv, drives, p, rates, dt);
			}

			if (produced + analysed > 0 && (!lastReport.TryGetValue(pv.vesselID, out float t) || Time.realtimeSinceStartup - t > 20))
			{
				lastReport[pv.vesselID] = Time.realtimeSinceStartup;
				Debug.Log($"[RealisticScience] background work {pv.vesselName}: +{Fmt.Size(produced)} data, {Fmt.Size(analysed)} analysed in {dt:F0} s"
					+ (rates == null ? " (no BRP rates, full rate)" : ""));
			}
		}

		static double Rate(Dictionary<uint, double> rates, ProtoPartModuleSnapshot m)
		{
			if (rates == null) return 1;
			uint id = 0;
			m.moduleValues.TryGetValue("persistentId", ref id);
			// a module BRP knows nothing about was not running when the vessel was unloaded
			return rates.TryGetValue(id, out double r) ? Math.Max(Math.Min(r, 1), 0) : 0;
		}

		// ------------------------------------------------------------------ experiments

		/// <returns>true when nothing is left to collect for the subject (the module's subjectDone, for the Vessels tab)</returns>
		static bool Produce(List<Drive> drives, ProtoPartModuleSnapshot m, RealisticExperiment def, string subjectID, double rate, double dt)
		{
			if (rate <= 0 || !Flag(m, "running") || !Active(m) || Flag(m, "resetRequired") || !def.Valid) return false;

			double resetUntil = 0, supply = -1;
			m.moduleValues.TryGetValue("resetUntil", ref resetUntil);
			m.moduleValues.TryGetValue("supply", ref supply);
			if (Planetarium.GetUniversalTime() < resetUntil) return false;

			ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(subjectID);
			if (subject == null) return false;

			double total = def.TotalSize;
			if (total <= 0 || def.RunDuration <= 0) return false;
			double credited = subject.scienceCap > 0 ? subject.science / subject.scienceCap : 0;
			double onBoard = 0;
			foreach (Drive d in drives)
			{
				foreach (ConfigNode f in d.Files) if (f.GetValue("subject") == subjectID) onBoard += Num(f, "size");
				foreach (ConfigNode s in d.Samples) if (s.GetValue("subject") == subjectID) onBoard += Num(s, "size");
			}

			double left = total * (1 - credited) - onBoard;
			double x = total / Math.Max(def.RunDuration, 1) * dt * rate;
			x = Math.Min(x, left);
			if (def.UsesSupply && supply >= 0) x = Math.Min(x, supply * total);
			if (x <= 1e-9) return left <= 1e-9;

			double science = subject.scienceCap / total;
			double stored = def.IsSampleKind
				? AddSample(drives, subjectID, subject.title, x, x * science)
				: AddFile(drives, subjectID, subject.title, x, x * science);
			if (stored <= 0) return false;
			produced += stored;

			if (def.UsesSupply && supply >= 0)
			{
				supply = Math.Max(supply - stored / total, 0);
				m.moduleValues.SetValue("supply", supply, true);
				if (supply <= 1e-9) m.moduleValues.SetValue("resetRequired", true, true);
			}
			return left - stored <= 1e-9;
		}

		/// <summary>one point of an unloaded vessel's path: what the conditions of an experiment are there</summary>
		public class Sample
		{
			public CelestialBody body;
			public ExperimentSituations sit;
			public double altitude;     // above sea level
			public bool shadow;         // hidden from the sun by a body
			public double lat, lon;     // body-fixed, degrees

			string biome, displayBiome;
			public void Biome(ScienceExperiment exp, out string biomeName, out string display)
			{
				if (!exp.BiomeIsRelevantWhile(sit)) { biomeName = display = string.Empty; return; }
				if (biome == null)
				{
					biome = ScienceUtil.GetExperimentBiome(body, lat, lon);
					displayBiome = ScienceUtil.GetBiomedisplayName(body, biome);
				}
				biomeName = biome;
				display = displayBiome;
			}
		}

		// Points of the path between the last pass and now. The times are spread by the golden ratio instead of
		// evenly: a pass much longer than the orbit would otherwise see the same phase at every point.
		static List<Sample> Samples(ProtoVessel pv, double dt)
		{
			int index = pv.orbitSnapShot != null ? pv.orbitSnapShot.ReferenceBodyIndex : -1;
			if (index < 0 || index >= FlightGlobals.Bodies.Count) return null;

			CelestialBody body = FlightGlobals.Bodies[index];
			bool onSurface = pv.situation == Vessel.Situations.LANDED || pv.situation == Vessel.Situations.SPLASHED
				|| pv.situation == Vessel.Situations.PRELAUNCH;
			Orbit orbit = onSurface ? null : pv.orbitSnapShot.Load();
			CelestialBody sun = Planetarium.fetch.Sun;
			double now = Planetarium.GetUniversalTime();

			var list = new List<Sample>();
			int n = 1 + (int)Math.Min(15, dt / 30);
			for (int i = 0; i < n; i++)
			{
				double ut = now - dt * ((0.5 + i * 0.6180339887) % 1);
				// how far the body has turned since now: the surface point moves in the Planetarium frame
				double spin = body.rotates && body.rotationPeriod > 0 ? 360 * (ut - now) / body.rotationPeriod : 0;
				Vector3d center = body.getTruePositionAtUT(ut), pos;
				var s = new Sample { body = body };

				if (onSurface)
				{
					s.lat = pv.latitude;
					s.lon = pv.longitude;
					s.altitude = pv.altitude;
					s.sit = pv.situation == Vessel.Situations.SPLASHED ? ExperimentSituations.SrfSplashed : ExperimentSituations.SrfLanded;
					pos = center + body.GetRelSurfacePosition(pv.latitude, pv.longitude + spin, pv.altitude).xzy;
				}
				else
				{
					pos = orbit.getTruePositionAtUT(ut);
					Vector3d rel = pos - center;
					s.altitude = rel.magnitude - body.Radius;
					Vector3d world = body.position + rel.xzy;
					s.lat = body.GetLatitude(world);
					s.lon = ((body.GetLongitude(world) - spin) % 360 + 540) % 360 - 180;
					s.sit = body.atmosphere && s.altitude < body.atmosphereDepth
						? (s.altitude < body.scienceValues.flyingAltitudeThreshold ? ExperimentSituations.FlyingLow : ExperimentSituations.FlyingHigh)
						: (s.altitude < body.scienceValues.spaceAltitudeThreshold ? ExperimentSituations.InSpaceLow : ExperimentSituations.InSpaceHigh);
				}

				// hidden from the sun by any body between the vessel and the sun
				Vector3d toSun = sun.getTruePositionAtUT(ut) - pos;
				double dist = toSun.magnitude;
				Vector3d dir = toSun / dist;
				foreach (CelestialBody b in FlightGlobals.Bodies)
				{
					if (b == sun) continue;
					Vector3d toBody = b.getTruePositionAtUT(ut) - pos;
					double along = Vector3d.Dot(toBody, dir);
					if (along <= 0 || along >= dist) continue;
					if (toBody.sqrMagnitude - along * along < b.Radius * b.Radius) { s.shadow = true; break; }
				}
				list.Add(s);
			}
			return list;
		}

		static double AddFile(List<Drive> drives, string subject, string title, double size, double science)
		{
			double left = size, done = 0;
			// the drive that already holds this subject first
			foreach (Drive d in drives.OrderByDescending(d => d.Files.Any(f => f.GetValue("subject") == subject)))
			{
				if (left <= 1e-12) break;
				double fit = Math.Min(left, d.Free);
				if (fit <= 0) continue;

				ConfigNode node = d.Files.FirstOrDefault(f => f.GetValue("subject") == subject);
				double part = science * (fit / size);
				if (node == null)
				{
					node = d.module.moduleValues.AddNode("FILE");
					node.AddValue("subject", subject);
					node.AddValue("title", title);
					node.AddValue("size", fit);
					node.AddValue("science", part);
					node.AddValue("send", d.autoSend);
				}
				else
				{
					node.SetValue("size", Num(node, "size") + fit, true);
					node.SetValue("science", Num(node, "science") + part, true);
				}
				left -= fit;
				done += fit;
			}
			return done;
		}

		static double AddSample(List<Drive> drives, string subject, string title, double size, double science)
		{
			foreach (Drive d in drives)
			{
				ConfigNode node = d.Samples.FirstOrDefault(s => s.GetValue("subject") == subject);
				if (node == null)
				{
					if (d.FreeSlots < 1) continue;
					node = d.module.moduleValues.AddNode("SAMPLE");
					node.AddValue("subject", subject);
					node.AddValue("title", title);
					node.AddValue("size", size);
					node.AddValue("science", science);
					node.AddValue("analyze", true);
				}
				else
				{
					node.SetValue("size", Num(node, "size") + size, true);
					node.SetValue("science", Num(node, "science") + science, true);
				}
				return size;
			}
			return 0;
		}

		// ------------------------------------------------------------------ laboratories

		static void Analyse(ProtoVessel pv, List<Drive> drives, ProtoPartSnapshot p, Dictionary<uint, double> rates, double dt)
		{
			Part prefab = p.partInfo.partPrefab;
			List<RealisticLab> defs = prefab.FindModulesImplementing<RealisticLab>();
			double levels = 0;
			bool scientist = false;
			foreach (ProtoCrewMember k in p.protoModuleCrew)
				if (k.trait == "Scientist") { scientist = true; levels += k.experienceLevel; }

			double work = 0;
			int i = 0;
			foreach (ProtoPartModuleSnapshot m in p.modules)
			{
				if (m.moduleName != nameof(RealisticLab) || i >= defs.Count) continue;
				RealisticLab def = defs[i++];
				if (!Flag(m, "running") || !Active(m) || (def.requireScientist && !scientist)) continue;

				double bonus = Math.Min(1 + levels * Settings.ScientistLevelBonus, Settings.MaxLabBonus);
				work += def.analysisRate * RealisticLab.SizeFactor(prefab) * Math.Max(bonus, 1) * dt * Rate(rates, m);
			}
			if (work <= 0) return;

			foreach (Drive d in drives)
			{
				foreach (ConfigNode s in d.Samples)
				{
					if (work <= 1e-12) return;
					bool analyse = true;
					s.TryGetValue("analyze", ref analyse);
					double size = Num(s, "size");
					if (!analyse || size <= 0) continue;

					double take = Math.Min(work, size);
					double science = Num(s, "science") * (take / size);
					string subject = s.GetValue("subject"), title = s.GetValue("title");

					double stored = AddFile(drives, subject, title, take, science);
					if (stored <= 0) return; // no room for the results: the analysis waits
					work -= stored;
					analysed += stored;

					size -= stored;
					if (size <= 1e-9) d.module.moduleValues.RemoveNode(s);
					else
					{
						s.SetValue("size", size, true);
						s.SetValue("science", Math.Max(Num(s, "science") - science * (stored / take), 0), true);
					}
				}
			}
		}
	}

	/// <summary>
	/// BRP's own numbers, through its public API by reflection (it targets a newer framework than KSP mods can
	/// reference, and the mod has to run without it).
	/// </summary>
	public static class BrpLink
	{
		static System.Reflection.PropertyInfo converters;
		static System.Reflection.FieldInfo moduleId, rate;
		static bool warned;

		/// <returns>module persistentId -> converter Rate (share of the demand served); null when BRP is not there</returns>
		public static Dictionary<uint, double> Rates(Vessel v)
		{
			try
			{
				VesselModule processor = v.vesselModules.Find(m => m.GetType().Name == "BackgroundResourceProcessor");
				if (processor == null) return null;

				if (converters == null)
					converters = processor.GetType().GetProperty("Converters");
				if (converters == null) return null;

				var rates = new Dictionary<uint, double>();
				foreach (object c in (System.Collections.IEnumerable)converters.GetValue(processor, null))
				{
					if (moduleId == null)
					{
						moduleId = c.GetType().GetField("ModuleId");
						rate = c.GetType().GetField("Rate");
					}
					var id = (uint?)moduleId.GetValue(c);
					if (id.HasValue) rates[id.Value] = (double)rate.GetValue(c);
				}
				return rates;
			}
			catch (Exception e)
			{
				if (!warned) Debug.LogWarning("[RealisticScience] BRP converter rates unavailable, background work runs at full rate: " + e.Message);
				warned = true;
				return null;
			}
		}
	}
}
