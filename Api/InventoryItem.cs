using System.Globalization;
using Game;
using SCIENEW;
using SCIENEW.Utils;

namespace EBoyTerminal.Api;

/// <summary>使用游戏合成标识和工业配方的 I-/N-/D-/H- 格式。未知输入不能当作库存为零。</summary>
internal readonly record struct InventoryItem(int Value, int Count) {
    public static InventoryItem Read(IInventory inventory, int index) {
        int count = inventory.GetSlotCount(index);
        if (count == 0) return default;
        int value = inventory.GetSlotValue(index);
        int contents = Terrain.ExtractContents(value);
        // 工业方块的渲染路径可能把越界数据回退为编号 0，产线不能按这种替代品计数。
        bool valid = BlocksManager.Blocks[contents] switch {
            null or AirBlock => false,
            BaseItemBlock => Terrain.ExtractData(value) < ItemsBlockManager.Items?.Length,
            BaseNormalBlock => Terrain.ExtractData(value) < NormalBlockManager.Blocks?.Length,
            BaseDeviceBlock => DevicesUtils.GetDeviceIndex(value) < DevicesBlockManager.Devices?.Length,
            BaseDamageableItemBlock => Terrain.ExtractData(DamageableItemManager.SetDamage(value, 0)) < DamageableItemManager.Items?.Length,
            _ => true
        };
        if (count < 0 || contents == 0 || !valid) throw InvalidReading();
        return new(value, count);
    }

    public string? Id() {
        if (Count == 0) return null;
        string id = RecipesUtils.BlockToCratingID(Value);
        if (id.EndsWith(":0", StringComparison.Ordinal)) id = id[..^2];
        if (string.IsNullOrWhiteSpace(id) || id[0] == ':' || id is "I-" or "N-" or "D-" or "H-") {
            throw InvalidReading();
        }
        return id;
    }

    public bool Matches(int requested) {
        int value = Terrain.ReplaceLight(Value, 0);
        return BlocksManager.Blocks[Terrain.ExtractContents(value)] switch {
            BaseDeviceBlock => DevicesUtils.SetInnerData(value, 0) == requested,
            BaseDamageableItemBlock => DamageableItemManager.SetDamage(value, 0) == requested,
            _ => value == requested
        };
    }

    public static int Resolve(string item) {
        string name = item.Trim();
        if (name.Length > 2 && name[1] == '-') {
            string key = name[2..];
            int value = name[0] switch {
                'I' => ItemsBlockManager.IdMap?.GetValueOrDefault(key) ?? 0,
                'N' => NormalBlockManager.IdMap?.GetValueOrDefault(key) ?? 0,
                'D' => DevicesBlockManager.IdMap?.GetValueOrDefault(key)?.FirstOrDefault() ?? 0,
                'H' => DamageableItemManager.IdMap?.GetValueOrDefault(key) ?? 0,
                _ => 0
            };
            if (Terrain.ExtractContents(value) == 0) throw InvalidItem();
            return value;
        }

        int colon = name.IndexOf(':');
        string id = colon < 0 ? name : name[..colon];
        int data = 0;
        if (id.Length == 0 || colon >= 0 && (!int.TryParse(name.AsSpan(colon + 1), NumberStyles.None,
            CultureInfo.InvariantCulture, out data) || Terrain.ExtractData(Terrain.MakeBlockValue(0, 0, data)) != data)) {
            throw InvalidItem();
        }
        // 只匹配本世界已注册的普通物品。不要把来自玩家循环的任意字符串写入全局配方缓存。
        int contents = 0;
        foreach (Block block in BlocksManager.Blocks) {
            if (block == null || block.BlockIndex == 0 || block.CraftingId != id
                || block is BaseItemBlock or BaseNormalBlock or BaseDeviceBlock or BaseDamageableItemBlock) continue;
            if (contents != 0 && contents != block.BlockIndex) {
                throw new TerminalApiException(TerminalApiError.InvalidArgument, "ambiguous item ID");
            }
            contents = block.BlockIndex;
        }
        if (contents == 0) throw InvalidItem();
        return Terrain.MakeBlockValue(contents, 0, data);
    }

    static TerminalApiException InvalidItem() => new(TerminalApiError.InvalidArgument, "unknown or invalid item ID");
    static TerminalApiException InvalidReading() => new(TerminalApiError.InvalidTarget, "invalid inventory reading");
}
