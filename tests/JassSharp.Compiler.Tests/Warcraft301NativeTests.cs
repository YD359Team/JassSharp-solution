using Xunit;
using JassSharp;
using JassSharp.Runtime;

namespace JassSharp.Compiler.Tests;

public sealed class Warcraft301NativeTests
{
    [Theory]
    [InlineData("BlzResetUnitAttack", "void", "unit,int")]
    [InlineData("BlzGetUnitAbilityCooldownPercent", "float", "unit,int")]
    [InlineData("BlzGetUnitAbilityCooldownRemaining", "float", "unit,int")]
    [InlineData("BlzGetUnitAbilityCooldown", "float", "unit,int,int")]
    [InlineData("BlzSetUnitAbilityCooldownRemaining", "void", "unit,int,float")]
    [InlineData("BlzSetUnitAbilityCooldownPercent", "void", "unit,int,float")]
    [InlineData("BlzAdjustUnitAbilityCooldownRemaining", "void", "unit,int,float")]
    [InlineData("BlzAdjustUnitAbilityCooldownPercent", "void", "unit,int,float")]
    [InlineData("BlzStartUnitAbilityCooldown", "void", "unit,int,float")]
    [InlineData("BlzEndUnitAbilityCooldown", "void", "unit,int")]
    [InlineData("BlzUnitEnableAuras", "void", "unit,bool,bool")]
    [InlineData("BlzSetSpecialEffectAnimationBlendTime", "void", "effect,float")]
    [InlineData("BlzQueueSpecialEffectAnimation", "void", "effect,string")]
    [InlineData("BlzSetSpecialEffectAnimation", "void", "effect,string")]
    [InlineData("BlzResetUnitTalents", "void", "unit")]
    [InlineData("ChooseRandomItemExWithFilterAndIncludes", "int", "itemtype,int,equipmentType,itemTag,bool,bool")]
    [InlineData("BlzUnitHeal", "float", "unit,unit,float,bool,bool")]
    [InlineData("BlzRemoveEffect", "void", "effect")]
    [InlineData("BlzSetCameraAllowsHotkeyTargetLock", "void", "bool")]
    [InlineData("BlzGetCameraAllowsHotkeyTargetLock", "bool", "")]
    [InlineData("SetThematicMusicAbsoluteVolume", "void", "int")]
    [InlineData("BlzGetEquippedItem", "item", "")]
    [InlineData("BlzGetUnequippedItem", "item", "")]
    [InlineData("BlzIsItemEquipped", "bool", "item")]
    [InlineData("BlzIsItemInBag", "bool", "item")]
    [InlineData("BlzGetItemEquipmentType", "equipmentType", "item")]
    [InlineData("BlzGetItemTag", "itemTag", "item")]
    [InlineData("BlzUnitEquipItem", "bool", "unit,item")]
    [InlineData("BlzUnitUnequipItem", "void", "unit,item")]
    [InlineData("BlzUnitUnequipItemFromSlot", "item", "unit,loadoutslot")]
    [InlineData("BlzUnitHasItemBagged", "bool", "unit,item")]
    [InlineData("BlzUnitExtendedInventorySize", "int", "unit")]
    [InlineData("BlzUnitItemInBagSlot", "item", "unit,int")]
    [InlineData("BlzUnitItemInEquipmentSlot", "item", "unit,loadoutslot")]
    [InlineData("BlzUnitHasItemEquipped", "bool", "unit,item")]
    [InlineData("BlzUnitHasLoadoutSlotEmpty", "bool", "unit,loadoutslot")]
    [InlineData("BlzUnitHasAnyItemEquiped", "bool", "unit")]
    [InlineData("BlzUnitHasItemEquipmentOfType", "bool", "unit,equipmentType")]
    [InlineData("BlzUnitCanEquipItemOfEquipmentType", "bool", "unit,equipmentType")]
    [InlineData("BlzSetItemColor", "void", "item,playercolor")]
    public void Warcraft301Native_HasMatchingSignatureAndCatalogEntry(
        string name,
        string returnType,
        string parameterTypes)
    {
        Assert.True(NativeSigs.Map.TryGetValue(name, out var signature));
        Assert.Equal(returnType, signature!.ReturnType);
        string[] expectedParameters = parameterTypes.Length == 0
            ? Array.Empty<string>()
            : parameterTypes.Split(',');
        Assert.Equal(expectedParameters, signature.Params);
        Assert.Contains(name, NativeCatalog.Natives);
    }

    [Theory]
    [InlineData("BlzDeleteHeroAbility")]
    [InlineData("BlzFourCC2S")]
    [InlineData("BlzS2FourCC")]
    [InlineData("BlzGetDestructableSkin")]
    [InlineData("BlzSetDestructableSkin")]
    public void UnverifiedOrUnavailableHiddenNative_IsNotRegistered(string name)
    {
        // These declarations are removed, commented out, or hidden/non-portable in the
        // public API references. They must not be exposed as supported retail natives
        // without runtime verification for the target Warcraft III client.
        Assert.False(NativeSigs.Map.ContainsKey(name));
        Assert.DoesNotContain(name, NativeCatalog.Natives);
    }
}
