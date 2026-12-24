using System.Collections.Generic;
using UnityEngine;

// Player-side crafting driven by the HUD menu's Crafting tab (CraftingTabUI). The
// tab only needs to know what's craftable (HasIngredients/StationSatisfied); clicking
// a blueprint calls TryCraft here, which either hands the player an Instant output or
// spawns a PlacementGhost for a Placeable one. Instant recipes take their ingredients
// from the hands and the worn bag (Inventory) together, and hand the output to the
// player the way an E press would (Inventory.TryTake: a Big item into a free hand,
// the rest -- gear included -- into the bag); a recipe whose output
// would have nowhere to go isn't crafted. Recipes live in a central RecipeBook.
// Ingredients also come out of chests: after the hands and bag, from any chest within
// chestReach of the player, and of the workbench the player stands at (workbench
// recipes use only those), so a stocked chest beside the bench is a pantry.
[RequireComponent(typeof(Hands))]
public class CraftingController : MonoBehaviour
{
    public RecipeBook book;
    public float placeDistance = 1.5f;   // max range from the player a placement ghost can be placed
    public Camera cam;

    [Tooltip("A chest this close to the player, or to the workbench the player is at, " +
             "lends its contents to crafting.")]
    public float chestReach = 3f;

    [Tooltip("World-space prompt used by a placed structure to ask for materials.")]
    public InteractPrompt buildPromptPrefab;

    Hands hands;
    Inventory inventory;   // the bag: ingredients too, and the router for the output

    void Awake()
    {
        hands = GetComponent<Hands>();
        inventory = GetComponent<Inventory>();
    }

    // The chests whose contents `recipe` may use. Workbench recipes: those within
    // chestReach of the workbench the player stands at. Every other recipe: those within
    // chestReach of the player, plus -- standing at a workbench -- the ones beside it.
    List<Chest> ReachableChests(Recipe recipe)
    {
        Vector2 player = transform.GroundPos();
        bool atBench = false;
        Vector2 bench = player;
        foreach (Station station in FindObjectsByType<Station>(FindObjectsInactive.Exclude))
            if (station.type == StationType.Workbench && Vector2.Distance(player, station.transform.GroundPos()) <= station.reach)
            {
                atBench = true;
                bench = station.transform.GroundPos();
                break;
            }

        bool needsBench = (recipe.requiredStation & StationType.Workbench) != StationType.None && atBench;
        var found = new List<Chest>();
        foreach (Chest chest in Chest.All)
        {
            Vector2 at = chest.transform.GroundPos();
            bool nearBench = atBench && Vector2.Distance(bench, at) <= chestReach;
            bool nearPlayer = Vector2.Distance(player, at) <= chestReach;
            if (needsBench ? nearBench : nearPlayer || nearBench) found.Add(chest);
        }
        return found;
    }

    public StationType NearbyStationTypes()
    {
        StationType types = StationType.None;
        foreach (Station station in FindObjectsByType<Station>(FindObjectsInactive.Exclude))
        {
            float distance = Vector2.Distance(transform.GroundPos(), station.transform.GroundPos());
            if (distance <= station.reach) types |= station.type;
        }
        return types;
    }

    public bool StationSatisfied(Recipe recipe, StationType stations) =>
        recipe.requiredStation == StationType.None || (stations & recipe.requiredStation) != StationType.None;

    // Whether the player has enough of every ingredient, in the hands, the bag and the
    // chests in reach together (Instant recipes draw from all; Placeable ones are fed
    // after placement so this always reads true for them).
    public bool HasIngredients(Recipe recipe) =>
        recipe.kind == RecipeKind.Placeable || TryMatchIngredients(recipe, out _);

    // For the audio layer: an Instant recipe crafted (a Placeable one raises
    // PlacementGhost.Began instead), and a craft that a requirement refused.
    public event System.Action<Recipe> Crafted;
    public event System.Action<Recipe> CraftFailed;

    // --- timed crafting: the Craft button starts a recipe's craftTime; when it runs out
    // the recipe is crafted (TryCraft), so the requirements are checked again then. ---

    public Recipe Current { get; private set; }   // the recipe being crafted, or null
    public float Progress => Current == null ? 0f : Current.craftTime <= 0f ? 1f : Mathf.Clamp01(elapsed / Current.craftTime);
    // a timed craft ended: crafted (true) or refused at the end (false)
    public event System.Action<Recipe, bool> CraftCompleted;

    float elapsed;

    // Start crafting `recipe`; false (and CraftFailed) if it can't be crafted right now.
    public bool BeginCraft(Recipe recipe)
    {
        if (recipe == null || Current != null) return false;
        if (PlacementGhost.AnyActive || !StationSatisfied(recipe, NearbyStationTypes()) || !HasIngredients(recipe))
        {
            CraftFailed?.Invoke(recipe);
            return false;
        }
        Current = recipe;
        elapsed = 0f;
        if (recipe.craftTime <= 0f) Finish();
        return true;
    }

    public void CancelCraft() => Current = null;

    void Update()
    {
        if (Current == null) return;
        elapsed += Time.deltaTime;   // game time: pausing pauses the craft
        if (elapsed >= Current.craftTime) Finish();
    }

    void Finish()
    {
        Recipe recipe = Current;
        Current = null;
        CraftCompleted?.Invoke(recipe, TryCraft(recipe));
    }

    // Attempt to craft/begin-placing a recipe; false if a requirement isn't met.
    public bool TryCraft(Recipe recipe)
    {
        bool done = Craft(recipe);
        if (recipe != null && !done) CraftFailed?.Invoke(recipe);
        return done;
    }

    bool Craft(Recipe recipe)
    {
        if (recipe == null || recipe.output == null || recipe.output.prefab == null) return false;
        if (!StationSatisfied(recipe, NearbyStationTypes())) return false;
        if (PlacementGhost.AnyActive) return false;   // one placement at a time

        if (recipe.kind == RecipeKind.Placeable)
        {
            PlacementGhost.Begin(recipe, transform, cam, placeDistance, buildPromptPrefab);
            return true;
        }

        if (!TryMatchIngredients(recipe, out List<Draw> draws)) return false;

        if (!HasRoomForOutput(recipe.output, draws)) return false;

        foreach (Draw d in draws)
        {
            if (d.chest != null) d.chest.Consume(d.slot, d.amount);
            else if (d.fromBag) inventory.Consume(d.slot, d.amount);
            else hands.Consume(d.side, d.amount);
        }

        GameObject output = Instantiate(recipe.output.prefab, transform.GroundPos().ToWorld(), Quaternion.identity);
        // checked above, so this only misses if something changed in between; then
        // the output simply lies at the player's feet
        if (inventory != null) inventory.TryTake(output.GetComponent<WorldItem>());
        Crafted?.Invoke(recipe);
        return true;
    }

    // Where an ingredient is drawn from: a hand, a bag slot, or a chest's slot.
    struct Draw
    {
        public Chest chest;
        public bool fromBag;
        public HandSide side;
        public int slot;
        public int amount;
    }

    // Find every ingredient in the hands first, then the bag, then the chests in reach, splitting an amount
    // across as many stacks as it takes. What's left of each stack is tracked, so two
    // ingredients of the same item never count one stack twice.
    bool TryMatchIngredients(Recipe recipe, out List<Draw> draws)
    {
        draws = new List<Draw>();
        if (recipe.ingredients == null || recipe.ingredients.Length == 0) return false;

        int[] handLeft = { hands.IsHolding(HandSide.Left) ? 1 : 0, hands.IsHolding(HandSide.Right) ? 1 : 0 };
        int capacity = inventory != null ? inventory.Capacity : 0;
        int[] slotLeft = new int[capacity];
        for (int i = 0; i < capacity; i++) slotLeft[i] = inventory.Count(i);

        List<Chest> chests = ReachableChests(recipe);
        var chestLeft = new int[chests.Count][];
        for (int c = 0; c < chests.Count; c++)
        {
            chestLeft[c] = new int[chests[c].Capacity];
            for (int i = 0; i < chestLeft[c].Length; i++) chestLeft[c][i] = chests[c].Count(i);
        }

        foreach (Ingredient ingredient in recipe.ingredients)
        {
            if (ingredient.item == null) return false;
            int remaining = ingredient.amount;

            foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
            {
                if (remaining == 0) break;
                if (!ingredient.item.Matches(ItemIn(hands.Held(side)))) continue;
                int take = Mathf.Min(remaining, handLeft[(int)side]);
                if (take <= 0) continue;
                handLeft[(int)side] -= take;
                remaining -= take;
                draws.Add(new Draw { side = side, amount = take });
            }

            for (int i = 0; i < capacity && remaining > 0; i++)
            {
                if (!ingredient.item.Matches(ItemIn(inventory.Item(i)))) continue;
                int take = Mathf.Min(remaining, slotLeft[i]);
                if (take <= 0) continue;
                slotLeft[i] -= take;
                remaining -= take;
                draws.Add(new Draw { fromBag = true, slot = i, amount = take });
            }

            for (int c = 0; c < chests.Count && remaining > 0; c++)
                for (int i = 0; i < chestLeft[c].Length && remaining > 0; i++)
                {
                    if (!ingredient.item.Matches(ItemIn(chests[c].Item(i)))) continue;
                    int take = Mathf.Min(remaining, chestLeft[c][i]);
                    if (take <= 0) continue;
                    chestLeft[c][i] -= take;
                    remaining -= take;
                    draws.Add(new Draw { chest = chests[c], slot = i, amount = take });
                }

            if (remaining > 0) return false;   // not enough of it in hands, bag and chests together
        }

        return true;
    }

    // Whether the output will have somewhere to go once the ingredients are used,
    // by the same routing as Inventory.TryTake: a Big item needs a hand that's free
    // (or that the recipe frees), anything else room in the bag.
    bool HasRoomForOutput(ItemDefinition output, List<Draw> draws)
    {
        if (inventory == null) return false;

        if (output.IsBig)
        {
            foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
                if (!hands.IsHolding(side) || draws.Exists(d => d.chest == null && !d.fromBag && d.side == side)) return true;
            return false;
        }

        int[] freed = new int[inventory.Capacity];
        foreach (Draw d in draws)
            if (d.chest == null && d.fromBag) freed[d.slot] += d.amount;
        return inventory.HasRoomFor(output, freed);
    }

    static ItemDefinition ItemIn(GameObject item)
    {
        if (item == null) return null;
        WorldItem worldItem = item.GetComponent<WorldItem>();
        return worldItem != null ? worldItem.item : null;
    }
}
