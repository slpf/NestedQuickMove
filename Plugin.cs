using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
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
    internal static ConfigEntry<bool> PrioritizeNestedStacks { get; private set; }

    public override void Load()
    {
        PrioritizeNestedStacks = Config.Bind("General", "Prioritize nested stacks", true,
            "Prefer matching stacks in nested containers over empty slots in the parent container.");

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
    [HarmonyAfter("QuickFindPatch", "AdjustQuickFindFlagsPatch")]
    public static void Prefix(Item item, ItemManipulator.EMoveItemOrder order, ref Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem> targets)
    {
        if (item == null || targets == null) return;

        List<CompoundItem> targetList = targets.ToList();
        
        if (targetList.Count == 0) return;

        bool findStacks = Plugin.PrioritizeNestedStacks.Value && item.StackMaxSize > 1
            && order.HasFlag(ItemManipulator.EMoveItemOrder.TryMerge)
            && order.HasFlag(ItemManipulator.EMoveItemOrder.PrioritizeTargetsOrder);
        
        int requiredSpace = order.HasFlag(ItemManipulator.EMoveItemOrder.TryTransfer) ? 1 : item.StackObjectsCount;
        HashSet<string> seen = new HashSet<string>(targetList.Select(target => target.Id));
        List<CompoundItem> ordered = new List<CompoundItem>(targetList.Count);
        List<CompoundItem> fallback = new List<CompoundItem>();

        foreach (CompoundItem topContainer in targetList)
        {
            if (topContainer.Template.ParentId.ToMongoId()?.Equals(StashParentId) == true)
            {
                ordered.Add(topContainer);
                continue;
            }

            List<CompoundItem> childTargets = targetList.Where(other => other != topContainer && other.IsChildOf(topContainer)).ToList();
            bool preferNested = findStacks && !item.IsChildOf(topContainer) && !HasStack(topContainer, item, requiredSpace);

            foreach (Item nested in topContainer.GetNotMergedItems())
            {
                if (nested is not CompoundItem sub || sub == item || seen.Contains(sub.Id)) continue;
                if (sub.Template.ParentId.ToMongoId()?.Equals(MagazineParentId) == true) continue;
                if (childTargets.Count > 0 && childTargets.Any(other => sub.IsChildOf(other))) continue;

                seen.Add(sub.Id);
                
                if (preferNested && HasStack(sub, item, requiredSpace))
                {
                    ordered.Add(sub);
                }
                else
                {
                    fallback.Add(sub);
                }
            }

            ordered.Add(topContainer);
        }

        if (ordered.Count == targetList.Count && fallback.Count == 0) return;

        ordered.AddRange(fallback);
        targets = ordered.ToIl2CppList();
    }

    private static bool HasStack(CompoundItem target, Item item, int requiredSpace)
    {
        Il2CppSystem.Collections.Generic.IEnumerable<IContainer> containers = target is InventoryEquipment equipment
            ? equipment.GetPrioritizedContainersForLoot(item)
            : target.Containers;
        if (containers == null) return false;

        return item is StackableItem ? ItemManipulator.TryFindMergeableItem(containers, item, out _, requiredSpace) : (from container in containers from candidate in container.Items where candidate.TemplateId == item.TemplateId && candidate.Id != item.Id select candidate).Any(candidate => candidate.StackObjectsCount > 0 && candidate.StackMaxSize - candidate.StackObjectsCount >= requiredSpace && item.IsSameItem(candidate));
    }
}
