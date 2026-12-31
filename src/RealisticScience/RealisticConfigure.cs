using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Choice of which experiments of a group are installed on this part. Picked in the VAB/SPH from a popup
	/// (ChooserPopup); in flight it can be changed while a working laboratory (powered, scientist aboard) is on the vessel.
	/// Experiments of the group (RealisticExperiment.configureId) that are not picked are inactive.
	/// </summary>
	public class RealisticConfigure : PartModule
	{
		public const string None = "None";

		[KSPField] public string configureId = string.Empty;
		[KSPField] public int slots = 1;
		[KSPField] public string title = Loc.T("Experiments");

		[KSPField(isPersistant = true)] public string slot0 = None;
		[KSPField(isPersistant = true)] public string slot1 = None;

		public bool IsSelected(string experimentID) =>
			experimentID == slot0 || (slots > 1 && experimentID == slot1);

		public string GetSlot(int i) => i == 0 ? slot0 : slot1;

		public void SetSlot(int i, string id)
		{
			if (i == 0) slot0 = id; else slot1 = id;
			// the same experiment cannot sit in two slots
			if (id != None && slots > 1) { if (i == 0 && slot1 == id) slot1 = None; if (i == 1 && slot0 == id) slot0 = None; }
			if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null) GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
		}

		public List<RealisticExperiment> Candidates =>
			part.Modules.OfType<RealisticExperiment>().Where(e => e.configureId == configureId).ToList();

		/// <summary>in flight: needs a working laboratory on the vessel</summary>
		public bool CanChange => HighLogic.LoadedSceneIsEditor || (HighLogic.LoadedSceneIsFlight && RealisticLab.AnyOperational(vessel));

		/// <summary>titles of the picked experiments, "none" when nothing is picked</summary>
		public string Selection()
		{
			var names = new List<string>();
			for (int i = 0; i < slots; i++)
			{
				string id = GetSlot(i);
				if (id == None) continue;
				ScienceExperiment def = ResearchAndDevelopment.GetExperiment(id);
				names.Add(def != null ? def.experimentTitle : id);
			}
			return names.Count == 0 ? Loc.T("none") : string.Join(", ", names);
		}

		public override string GetInfo() => (Loc.Ru ? $"{title}: слотов — {slots}, доступно — {Candidates.Count}" : $"{title}: {slots} slot(s), {Candidates.Count} available");

		public override void OnStart(StartState state)
		{
			if (!Candidates.Any(e => e.experimentID == slot0)) slot0 = None;
			if (!Candidates.Any(e => e.experimentID == slot1)) slot1 = None;
		}

		[KSPEvent(guiActiveEditor = true, guiActive = true, guiActiveUncommand = true, guiName = "#RealisticScience_Experiments", active = true)]
		public void OpenChooser() => ChooserPopup.Open(this);

		public void Update()
		{
			Events["OpenChooser"].guiName = $"{title}: {Selection()}";
			Events["OpenChooser"].guiActive = HighLogic.LoadedSceneIsFlight && CanChange;
		}
	}
}
