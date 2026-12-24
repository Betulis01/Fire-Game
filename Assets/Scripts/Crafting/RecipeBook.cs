using UnityEngine;

// Instant recipes hand their output straight into the player's hands (axe, torch).
// Placeable recipes spawn a transparent ghost of the output structure that the
// player positions in the world and then feeds materials into over time (campfire,
// workbench) — see PlacementGhost / BuildRequirement.
public enum RecipeKind { Instant, Placeable }

// One ingredient slot: `amount` of `item`, e.g. 2 Stick.
[System.Serializable]
public class Ingredient
{
    public ItemDefinition item;
    public int amount = 1;
}

// One conversion: gather `ingredients` and, if `requiredStation` is satisfied, get
// `output`. requiredStation = None means it crafts bare-handed/anywhere.
// Instant recipes draw their ingredients from the player's hands and worn bag;
// Placeable recipes from items fed to the placed ghost.
[System.Serializable]
public class Recipe
{
    public string displayName;
    public Ingredient[] ingredients;
    public ItemDefinition output;
    public StationType requiredStation = StationType.None;
    public RecipeKind kind = RecipeKind.Instant;
    [Tooltip("Seconds of game time from pressing Craft to the craft happening (0 = at once). " +
             "Ingredients are taken at the end.")]
    [Min(0f)] public float craftTime = 1f;
    [Tooltip("Played when an Instant recipe is crafted (CraftAudio): its category's sound.")]
    public SoundEvent craftSound;
}

// Central list of every recipe in the game. Assigned on the player's
// CraftingController and read by the HUD menu's Crafting tab.
[CreateAssetMenu(menuName = "Items/Recipe Book")]
public class RecipeBook : ScriptableObject
{
    public Recipe[] recipes;
}
