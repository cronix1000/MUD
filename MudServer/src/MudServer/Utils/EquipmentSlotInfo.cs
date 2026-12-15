namespace MudServer.Utils;

public static class EquipmentSlotInfo
{
    public sealed class SlotInfo
    {
        public EquipmentSlot slot;
        public string canonical;
        public string display;
        public int multiGroup;

        public SlotInfo(EquipmentSlot slot, string canonical, string display, int multiGroup)
        {
            this.slot = slot;
            this.canonical = canonical;
            this.display = display;
            this.multiGroup = multiGroup;
        }
    }

    private static readonly SlotInfo[] kRegistry =
    {
        new(EquipmentSlot.Helmet, "helmet", "Head", 0),
        new(EquipmentSlot.Chest, "chest", "Chest", 0),
        new(EquipmentSlot.Bracers, "bracers", "Bracers", 0),
        new(EquipmentSlot.Leggings, "leggings", "Leggings", 0),
        new(EquipmentSlot.MainArm, "main_hand", "Main Hand", 0),
        new(EquipmentSlot.OffHand, "off_hand", "Off Hand", 0),
        new(EquipmentSlot.Shoulders, "shoulders", "Shoulders", 0),
        new(EquipmentSlot.Knees, "knees", "Knees", 0),
        new(EquipmentSlot.Shoes, "shoes", "Boots", 0),
        new(EquipmentSlot.Necklace, "necklace", "Necklace", 0),
        new(EquipmentSlot.Back, "back", "Back", 0),
        new(EquipmentSlot.Waist, "waist", "Waist", 0),
        new(EquipmentSlot.Wrists, "wrists", "Wrists", 0),
        new(EquipmentSlot.Finger1, "ring1", "Ring 1", 1),
        new(EquipmentSlot.Finger2, "ring2", "Ring 2", 1),
        new(EquipmentSlot.Finger3, "ring3", "Ring 3", 1),
        new(EquipmentSlot.Finger4, "ring4", "Ring 4", 1),
        new(EquipmentSlot.Finger5, "ring5", "Ring 5", 1),
        new(EquipmentSlot.Finger6, "ring6", "Ring 6", 1),
        new(EquipmentSlot.Finger7, "ring7", "Ring 7", 1),
        new(EquipmentSlot.Finger8, "ring8", "Ring 8", 1),
        new(EquipmentSlot.Finger9, "ring9", "Ring 9", 1),
        new(EquipmentSlot.Finger10, "ring10", "Ring 10", 1),
    };

    public static SlotInfo GetSlotInfo(EquipmentSlot s)
    {
        int idx = (int)s;
        if (idx >= 0 && idx < kRegistry.Length)
        {
            return kRegistry[idx];
        }
        return kRegistry[0];
    }

    public static List<EquipmentSlot> SlotsInGroup(int group)
    {
        List<EquipmentSlot> result = new();
        foreach (SlotInfo info in kRegistry)
        {
            if (info.multiGroup == group)
            {
                result.Add(info.slot);
            }
        }
        return result;
    }

    public static EquipmentSlot ParseSlotString(string input)
    {
        string s = TextHelperFunctions.ToLower(input);
        s = new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray());

        foreach (SlotInfo info in kRegistry)
        {
            if (s == info.canonical)
                return info.slot;
        }

        if (s == "main")
            return EquipmentSlot.MainArm;
        if (s == "off")
            return EquipmentSlot.OffHand;
        if (s == "boots")
            return EquipmentSlot.Shoes;
        if (s == "amulet")
            return EquipmentSlot.Necklace;
        if (s == "neck")
            return EquipmentSlot.Necklace;
        if (s == "cloak")
            return EquipmentSlot.Back;
        if (s == "cape")
            return EquipmentSlot.Back;
        if (s == "belt")
            return EquipmentSlot.Waist;
        if (s == "vambraces")
            return EquipmentSlot.Wrists;
        if (s == "pauldrons")
            return EquipmentSlot.Shoulders;
        if (s == "legs")
            return EquipmentSlot.Leggings;
        if (s == "torso")
            return EquipmentSlot.Chest;
        if (s == "head")
            return EquipmentSlot.Helmet;
        if (s == "hands")
            return EquipmentSlot.Bracers;
        if (s == "feet")
            return EquipmentSlot.Shoes;

        if (s == "ring")
        {
            List<EquipmentSlot> slots = SlotsInGroup(1);
            return slots.Count == 0 ? EquipmentSlot.Default : slots[0];
        }

        if (s.StartsWith("finger", StringComparison.Ordinal) && s.Length > 6)
        {
            string num = s.Substring(6);
            if (!int.TryParse(num, out int idx))
            {
                return EquipmentSlot.Default;
            }
            if (idx >= 1 && idx <= 10)
            {
                List<EquipmentSlot> slots = SlotsInGroup(1);
                if (idx - 1 < slots.Count)
                    return slots[idx - 1];
            }
        }

        return EquipmentSlot.Default;
    }

    public static string SlotToString(EquipmentSlot s)
    {
        return GetSlotInfo(s).display;
    }

    public static EquipmentSlot PickLowestEmptyFinger(EquipmentComponent equip)
    {
        foreach (SlotInfo info in kRegistry)
        {
            if (info.multiGroup != 1)
                continue;
            if (!equip.slots.ContainsKey(info.slot))
                return info.slot;
        }
        return EquipmentSlot.Default;
    }

    public static EquipmentSlot PickFirstAllowedEmpty(EquipmentComponent equip, List<EquipmentSlot> allowed)
    {
        foreach (EquipmentSlot slot in allowed)
        {
            if (slot == EquipmentSlot.Default)
                continue;
            if (!equip.slots.ContainsKey(slot))
                return slot;
        }
        return EquipmentSlot.Default;
    }

    public static EquipmentSlot FindSlotOfEntity(EquipmentComponent equipment, int itemID)
    {
        foreach (KeyValuePair<EquipmentSlot, int> slot in equipment.slots)
        {
            if (slot.Value == itemID)
                return slot.Key;
        }
        return EquipmentSlot.Default;
    }
}
