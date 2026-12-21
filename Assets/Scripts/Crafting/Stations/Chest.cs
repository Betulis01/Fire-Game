using System;
using System.Collections;
using UnityEngine;

// A storage chest: `capacity` slots, each one stack of a Small item (the same rule as the
// bag). E opens it -- the lid swings up (the model's "opening" clip) and ChestPanelUI
// shows the slots beside the character menu; E again, Esc, or walking away closes it.
// Contents are real item objects kept inactive under the chest, like the bag's and the
// worn gear's, so an item is the same object whether it lies in the world, the bag or here.
// Sounds: LidOpened fires as the lid starts to rise, LidClosed when it lands (ChestAudio).
public class Chest : Interactable
{
    struct Stack
    {
        public GameObject item;
        public int count;
    }

    [Min(1)] public int capacity = 6;

    [Tooltip("Seconds into the closing clip when the lid lands (its sound plays then).")]
    [SerializeField] float closeSoundDelay = 0.43f;

    [Tooltip("How far the extra items of a spilled stack scatter around the drop point.")]
    [SerializeField] float spillScatter = 0.3f;

    Stack[] slots;
    Animator animator;
    Coroutine landing;

    // every chest that is built and active, for crafting to look through
    public static readonly System.Collections.Generic.List<Chest> All = new();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public bool IsOpen { get; private set; }
    public int Capacity => capacity;
    public string DisplayName => string.IsNullOrEmpty(promptText) ? "Chest" : promptText;

    public GameObject Item(int slot) => InRange(slot) ? slots[slot].item : null;
    public int Count(int slot) => InRange(slot) ? slots[slot].count : 0;

    // raised after anything moves in or out, so the panel can redraw
    public event Action Changed;
    public event Action LidOpened;
    public event Action LidClosed;

    void Awake()
    {
        slots = new Stack[capacity];
        animator = RenderUtil.AnimatorOf(GetComponent<ModelRig>());
    }

    public override bool Interact(PlayerController player)
    {
        ChestPanelUI panel = ChestPanelUI.Instance;
        if (panel == null) return false;
        panel.Toggle(this);
        return true;
    }

    // The lid: up while the panel shows this chest, down otherwise.
    public void SetOpen(bool open)
    {
        if (open == IsOpen) return;
        IsOpen = open;
        if (landing != null) { StopCoroutine(landing); landing = null; }

        if (open)
        {
            PlayLid("opening");
            LidOpened?.Invoke();
        }
        else
        {
            PlayLid("closing");
            landing = StartCoroutine(Land());
        }
    }

    IEnumerator Land()
    {
        yield return new WaitForSeconds(closeSoundDelay);
        landing = null;
        LidClosed?.Invoke();
    }

    void PlayLid(string state)
    {
        if (animator != null && RenderUtil.HasState(animator, state)) animator.CrossFadeInFixedTime(state, 0.05f);
    }

    // Put `count` of `item` (an item object, already out of its slot elsewhere) into the
    // chest: onto matching stacks with room first, the rest into an empty slot. Returns
    // how many didn't fit; those stay with the caller, and the object is only consumed
    // (stored or merged away) when it returns less than it was given.
    public int AddStack(GameObject item, int count)
    {
        if (item == null || count <= 0 || !item.TryGetComponent(out WorldItem wi) || wi.item == null || wi.item.IsBig)
            return count;

        int before = count;
        if (item.TryGetComponent(out Stackable stack))
            for (int i = 0; i < slots.Length && count > 0; i++)
            {
                if (slots[i].item == null || !SameItem(slots[i].item, item) || slots[i].count >= stack.maxStack) continue;
                int take = Mathf.Min(count, stack.maxStack - slots[i].count);
                slots[i].count += take;
                count -= take;
            }

        if (count == 0) Destroy(item);   // merged away entirely
        else
        {
            int empty = Array.FindIndex(slots, s => s.item == null);
            if (empty >= 0)
            {
                Store(empty, item, count);
                count = 0;
            }
        }

        if (count < before) Changed?.Invoke();
        return count;
    }

    // A bag slot's whole stack into the chest (dragged onto it). False when none of it fit.
    public bool Deposit(Inventory inventory, int bagSlot)
    {
        if (inventory == null || !inventory.TakeStack(bagSlot, out GameObject item, out int count)) return false;
        int left = AddStack(item, count);
        if (left > 0) inventory.RestoreStack(bagSlot, item, left);
        return left < count;
    }

    // A chest slot's whole stack into the bag. False when none of it fit.
    public bool Withdraw(int slot, Inventory inventory)
    {
        if (inventory == null || !InRange(slot) || slots[slot].item == null) return false;
        Stack s = slots[slot];
        slots[slot] = default;
        int left = inventory.AddStack(s.item, s.count);
        if (left > 0) Store(slot, s.item, left);
        Changed?.Invoke();
        return left < s.count;
    }

    // Drag between slots: move into an empty one, merge onto a matching stack, or swap.
    public void Move(int from, int to)
    {
        if (!InRange(from) || !InRange(to) || from == to || slots[from].item == null) return;
        Stack a = slots[from];
        Stack b = slots[to];

        if (b.item != null && SameItem(a.item, b.item) && a.item.TryGetComponent(out Stackable stack))
        {
            int take = Mathf.Min(a.count, stack.maxStack - b.count);
            if (take <= 0) return;
            slots[to].count += take;
            if (take == a.count)
            {
                slots[from] = default;
                Destroy(a.item);
            }
            else slots[from].count -= take;
        }
        else
        {
            slots[from] = b;
            slots[to] = a;
        }
        Changed?.Invoke();
    }

    // Use up part of a slot's stack (a crafting ingredient); the slot empties at zero.
    public void Consume(int slot, int amount)
    {
        if (!InRange(slot) || slots[slot].item == null || amount <= 0) return;
        slots[slot].count -= amount;
        if (slots[slot].count <= 0)
        {
            Destroy(slots[slot].item);
            slots[slot] = default;
        }
        Changed?.Invoke();
    }

    // A slot's whole stack onto the ground at `pos`: the item itself there, the rest
    // scattered around it.
    public void Spill(int slot, Vector3 pos)
    {
        if (!InRange(slot) || slots[slot].item == null) return;
        Stack s = slots[slot];
        slots[slot] = default;

        ItemEvents.RaiseSpilled(s.item.GetComponent<WorldItem>().item, pos, s.count);
        Place(s.item, pos);
        GameObject prefab = s.item.GetComponent<WorldItem>().item.prefab;
        for (int i = 1; i < s.count; i++)
        {
            GameObject copy = Instantiate(prefab);
            copy.GetComponent<WorldItem>().ShedSnow();
            Place(copy, pos + (UnityEngine.Random.insideUnitCircle * spillScatter).ToWorldDir());
        }
        Changed?.Invoke();
    }

    // In the chest an item is "held" (pickup collider off, never Dropped) and inactive.
    void Store(int slot, GameObject item, int count)
    {
        item.transform.SetParent(transform, false);
        item.GetComponent<WorldItem>().SetHeld(true);
        item.SetActive(false);
        slots[slot] = new Stack { item = item, count = count };
    }

    static void Place(GameObject item, Vector3 pos)
    {
        item.transform.SetParent(null);
        item.SetActive(true);
        WorldItem.RestOnGround(item, pos, 0f);
        item.GetComponent<WorldItem>().SetHeld(false);
        ItemEvents.RaiseLanded(item);
    }

    bool InRange(int slot) => slots != null && slot >= 0 && slot < slots.Length;

    static bool SameItem(GameObject a, GameObject b) =>
        a.GetComponent<WorldItem>().item == b.GetComponent<WorldItem>().item;
}
