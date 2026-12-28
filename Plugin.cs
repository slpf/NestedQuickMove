using System.Collections.Generic;
using System.Linq;
using BepInEx;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;

[assembly: AssemblyProduct("Nested Quick Move")]
[assembly: AssemblyTitle("Nested Quick Move")]
[assembly: AssemblyDescription("Quick move (CTRL+CLICK) searches nested containers for stacks and free slots")]
[assembly: AssemblyCopyright("SLPF")]
[assembly: AssemblyVersion("1.2.0")]
[assembly: AssemblyFileVersion("1.2.0")]
[assembly: AssemblyInformationalVersion("1.2.0")]

namespace NestedQuickMove;

[BepInPlugin("com.slpf.nestedquickmove", "NestedQuickMove", "1.2.0")]
[BepInDependency("com.sptushonka.core")]
public class Plugin : BasePlugin
{
    public override void Load()
    {
        new QuickFindPlacePatch().Enable();
    }
}

public class QuickFindPlacePatch : ModulePatch
{
    private static readonly MongoID StashParentId = new("566abbb64bdc2d144c8b457d");
    private static readonly MongoID MagazineParentId = new("5448bc234bdc2d3c308b4569");

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.QuickFindAppropriatePlace));
    }

    [PatchPrefix]
    [HarmonyPriority(Priority.Low)]
    [HarmonyAfter("xyz.drakia.quickmovetocontainer")]
    public static void Prefix(Item item, ref Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem> targets)
    {
        if (item == null || targets == null) return;

        var targetList = targets.ToList();

        if (!targetList.Any()) return;

        var allContainers = new List<CompoundItem>(targetList);

        foreach (var topContainer in targetList)
        {
            if (topContainer.Template.ParentId.ToMongoId()?.Equals(StashParentId) == true) continue;

            foreach (var nested in topContainer.GetNotMergedItems())
            {
                if (nested.Template.ParentId.ToMongoId()?.Equals(MagazineParentId) == true) continue;
                if (nested is CompoundItem sub && sub != topContainer && !allContainers.Contains(sub))
                {
                    allContainers.Add(sub);
                }
            }
        }

        if (allContainers.Count > targetList.Count)
        {
            targets = allContainers.ToIl2CppList();
        }
    }
}
