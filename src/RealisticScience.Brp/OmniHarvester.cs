using System;
using System.Collections.Generic;
using System.Reflection;
using BackgroundResourceProcessing.Behaviour;
using BackgroundResourceProcessing.Converter;

[assembly: KSPAssembly("RealisticScienceBRP", 1, 0)]
[assembly: KSPAssemblyDependency("BackgroundResourceProcessing", 0, 0, 0)]

namespace RealisticScience.Brp
{
	/// <summary>
	/// Background adapter for WildBlue's WBIGoldStrikeDrill, which is what WBIResources turns the stock drills into.
	/// BRP's harvester adapter only knows ModuleResourceHarvester.ResourceName, but this drill mines every resource of
	/// the biome: WBIOmniHarvester keeps them in resourceRatios, and its ResourceName is just the first of them (Dirt),
	/// so Ore would never be produced. Takes the outputs from resourceRatios instead, as WBIOmniHarvester.LoadRecipe does.
	/// </summary>
	public class BackgroundOmniHarvester : BackgroundResourceHarvester
	{
		static FieldInfo ratiosField;

		static List<ResourceRatio> Ratios(PartModule module)
		{
			if (ratiosField == null)
				for (Type t = module.GetType(); t != null && ratiosField == null; t = t.BaseType)
					ratiosField = t.GetField("resourceRatios", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			return ratiosField?.GetValue(module) as List<ResourceRatio>;
		}

		protected override ConstantConverter GetBaseRecipe(ModuleResourceHarvester module)
		{
			ConstantConverter recipe = base.GetBaseRecipe(module);
			List<ResourceRatio> ratios = Ratios(module);
			if (recipe == null || ratios == null || ratios.Count == 0) return recipe;

			recipe.Outputs.Clear();
			foreach (ResourceRatio r in ratios)
			{
				// WBIOmniHarvester.LoadRecipe dumps what does not fit: without it a full or missing Dirt tank would stall the Ore too
				ResourceRatio output = r;
				output.DumpExcess = true;
				recipe.Outputs.Add(output);
			}
			return recipe;
		}
	}
}
