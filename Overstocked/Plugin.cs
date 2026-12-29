using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using GorillaNetworking;
using GorillaNetworking.Store;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using Category = GorillaNetworking.CosmeticsController.CosmeticCategory;
using Item = GorillaNetworking.CosmeticsController.CosmeticItem;
using Bust = GorillaNetworking.Store.HeadModel_CosmeticStand.BustType;

namespace Overstocked;

[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class Plugin : BaseUnityPlugin
{
    private readonly Dictionary<Category, int> pages = new();
    private readonly DynamicCosmeticStand[] stands = new DynamicCosmeticStand[3];
    private Dictionary<Category, Item[]> catalog = new();
    private const Category Future = (Category)253;
    private const Category OG = (Category)254;
    private static readonly HashSet<string> RetiredIds = new()
    {
        "LBAAE", "LHABB", "LHABA", "LFAAZ", "LBAAZ"
    };
    private const Category Rare = Category.Count;
    private static readonly string[] RareIds =
    {
        "LBADE", "LBAGS", "LBASS", "LBANI", "LBAWN", "LBAAD", "LBAAK", "LMAPY"
    };

    private static string CategoryName(Category category) =>
        category == Future ? "FUTURE" : category == Rare ? "SPECIAL" : category == OG ? "OG" : category.ToString().ToUpperInvariant();

    private Category selected = Category.Hat;
    private GameObject display;
    private GameObject clear;
    private Util ui;
    private TextMeshPro pageLabel;
    private TextMeshPro balanceLabel;
    private BoardText board;
    private string pageText;
    private int displayedBalance;
    private bool newestFirst;
    private Dictionary<string, Item> byId;
    private readonly Outfit[] outfits = new Outfit[3];
    private HashSet<string> owned;
    private HashSet<string> bundled;
    private readonly Dictionary<string, long> releaseTicks = new();
    private readonly Dictionary<Category, GorillaPressableButton> keys = new();
    private float nextCheck;
    private string lastStatus;
    private static readonly Quaternion Face = Quaternion.Euler(45, 180, 180);

    private void WaitFor(string reason)
    {
        if (lastStatus != reason) Logger.LogInfo(reason);
        lastStatus = reason;
    }

    private void RefreshBoard()
    {
        string sr = $"SR: {displayedBalance:N0}";
        if (board != null && board.Ready) board.Set(sr, pageText);
        else if (balanceLabel) { balanceLabel.text = sr; pageLabel.text = pageText; }
    }

    private void LateUpdate()
    {
        if (display) board?.Refresh();
    }

    private void Update()
    {
        if (display)
        {
            foreach (var outfit in outfits) outfit?.Tick();
            var cosmetics = CosmeticsController.instance;
            if (cosmetics && displayedBalance != cosmetics.CurrencyBalance)
            {
                displayedBalance = cosmetics.CurrencyBalance;
                RefreshBoard();
                RefreshPriceColors();
            }
            return;
        }
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 3;
        var city = SceneManager.GetSceneByName("City");
        if (!city.isLoaded) return;
        try
        {
            var controller = CosmeticsController.instance;
            if (!controller || !controller.v2_isCosmeticPlayFabCatalogDataLoaded ||
                !StoreController.instance || !StoreController.instance.cosmeticsInitialized)
            {
                WaitFor("Waiting for store and catalog");
                return;
            }

            var objects = city.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<Transform>(true));
            var sofa = objects.FirstOrDefault(t => t.name.Equals("mirror sofa", StringComparison.OrdinalIgnoreCase));
            if (!sofa) { WaitFor("City has no mirror sofa"); return; }
            var source = Resources.FindObjectsOfTypeAll<DynamicCosmeticStand>()
                .Where(s => s && s.AddToCartButton && s.DisplayHeadModel && s.GorillaHeadModel &&
                    s.root && s.AddToCartButton.transform.IsChildOf(s.transform) &&
                    s.DisplayHeadModel.transform.IsChildOf(s.transform) && s.GorillaHeadModel.transform.IsChildOf(s.transform))
                .OrderByDescending(s => s.name == "DynamicCosmeticStand_CustomMap")
                .ThenByDescending(s => s.gameObject.scene == city).FirstOrDefault();
            if (!source) { WaitFor("Waiting for a complete stand prefab"); return; }

            bundled = new HashSet<string>(controller.allCosmetics.Where(x => x.itemCategory == Category.Set)
                .SelectMany(x => x.bundledItems ?? Array.Empty<string>()));
            owned = new HashSet<string>(controller.unlockedCosmetics.Select(x => x.itemName));
            catalog = controller.allCosmetics.Where(x => !x.isNullItem && !string.IsNullOrWhiteSpace(x.itemName)
                && x.itemName != "null" && x.itemCategory != Category.Count)
                .GroupBy(x => x.itemName).Select(g => g.First()).GroupBy(x => x.itemCategory)
                .ToDictionary(g => g.Key, g => g.ToArray());
            if (catalog.Count == 0) { WaitFor("Waiting for eligible cosmetics"); return; }
            byId = catalog.Values.SelectMany(group => group)
                .GroupBy(item => item.itemName.TrimEnd('.')).ToDictionary(g => g.Key, g => g.First());
            var rare = RareIds.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
            if (rare.Length > 0) catalog[Rare] = rare;
            if (rare.Length != RareIds.Length)
                Logger.LogWarning("Missing SPECIAL items: " + string.Join(", ", RareIds.Except(byId.Keys)));
            if (!catalog.ContainsKey(selected)) selected = catalog.Keys.First();
            if (!CosmeticsController.LoadedAllCosmeticsSO) { WaitFor("Waiting for season data"); return; }
            releaseTicks.Clear();
            foreach (GorillaTag.CosmeticSystem.CosmeticSO cosmetic in CosmeticsController.LoadedAllCosmeticsSO.sturdyAssetRefs)
            {

                if (!cosmetic || string.IsNullOrEmpty(cosmetic.info.playFabID)) continue;
                var season = cosmetic.info.season;
                if (season && season.releaseDate.dateTime != default)
                    releaseTicks[cosmetic.info.playFabID] = season.releaseDate.dateTime.Ticks;
            }
            var listed = new HashSet<string>();
            if (controller.catalogItems != null)
            {
                foreach (var entry in controller.catalogItems)
                {
                    if (entry.VirtualCurrencyPrices?.Count is not > 0 && entry.RealCurrencyPrices?.Count is not > 0)
                        continue;
                    if (entry.ItemId != null) listed.Add(entry.ItemId.TrimEnd('.'));
                    if (entry.Bundle?.BundledItems == null) continue;
                    foreach (var id in entry.Bundle.BundledItems)
                        if (id != null) listed.Add(id.TrimEnd('.'));
                }
            }
            long start = new DateTime(2021, 1, 1).Ticks;
            long end = new DateTime(2022, 7, 1).Ticks;
            var og = byId.Where(pair => RetiredIds.Contains(pair.Key) ||
                (controller.catalogItems?.Count > 0 && !listed.Contains(pair.Key)
                 && !RareIds.Contains(pair.Key) && pair.Key != "LSAAS"
                 && releaseTicks.TryGetValue(pair.Value.itemName, out var date)
                 && date >= start && date < end)).Select(pair => pair.Value).ToArray();
            if (og.Length > 0) catalog[OG] = og;
            long futureStart = new DateTime(2027, 1, 1).Ticks;
            var future = byId.Where(pair => pair.Key == "LFALG" ||
                (releaseTicks.TryGetValue(pair.Value.itemName, out var ticks) && ticks >= futureStart))
                .Select(pair => pair.Value).ToArray();
            if (future.Length > 0) catalog[Future] = future;
            Logger.LogInfo($"FUTURE: {future.Length} items dated January 2027 or later");
            Logger.LogInfo($"OG: {og.Length} items: {string.Join(", ", og.Select(item => item.itemName))}");
            SortCatalog();
            Logger.LogInfo($"Found season dates for {releaseTicks.Count} cosmetics");
            display = new GameObject("Overstocked Remastered");
            display.SetActive(false);
            display.transform.SetParent(sofa, false);
            for (int i = 0; i < 3; i++)
            {
                var stand = stands[i] = Instantiate(source, display.transform, false);
                stand.enabled = false;
                stand.StandName = "OverstockedSlot" + i;
                stand.thisCosmeticName = "";
                stand.transform.localPosition = new Vector3((i - 1) * .6f, -.2f, .45f);
                stand.transform.localRotation = Quaternion.Euler(270, 180, 0);
                stand.gameObject.SetActive(true);
            }
            ui = new Util(source);
            BuildControls();
            display.SetActive(true);
            Show(selected, 0);
            var console = objects.FirstOrDefault(t => t.name == "TryOnConsole");
            if (console)
                clear = ui.Button(console, "CLEAR", new Vector3(.1895f,.2657f,-.2043f),
                    Quaternion.identity, .16f, .065f, () =>
                    {
                        controller.ClearCheckoutAndCart(false);
                        Show(selected, 0);
                    });
            Logger.LogInfo($"Built {catalog.Count} categories using {source.name}");
            lastStatus = null;
        }
        catch (Exception e)
        {
            Cleanup();
            WaitFor(e.ToString());
        }
    }

    private void SortCatalog()
    {
        foreach (var category in catalog.Keys.ToArray())
            catalog[category] = catalog[category].OrderBy(item =>
                releaseTicks.TryGetValue(item.itemName, out long ticks)
                    ? (newestFirst ? -ticks : ticks)
                    : long.MaxValue).ToArray();
        pages.Clear();
    }

    private void BuildControls()
    {
        var root = display.transform;
        var cart = stands[1].AddToCartButton;
        var anchor = root.InverseTransformPoint(cart.transform.position);
        if (cart.buttonRenderer)
            anchor = root.InverseTransformPoint(cart.buttonRenderer.transform.TransformPoint(cart.buttonRenderer.localBounds.center));
        if (anchor.z < .2f || anchor.z > .42f) anchor = new Vector3(0, .05f, .30f);
        foreach (var stand in stands)
        {
            var buy = stand.AddToCartButton;
            buy.unpressedMaterial = ui.ivory;
            buy.pressedMaterial = ui.mint;
        }
        foreach (int direction in new[] { -1, 1 })
            ui.Button(root, direction < 0 ? "<" : ">", new Vector3(.3f * direction, anchor.y + .026f, anchor.z + .026f),
                Face, .09f, .16f, () => Show(selected, direction));

        var categories = catalog.Keys.OrderByDescending(c => c == Rare ? 3 : c == OG ? 2 : c == Future ? 1 : 0).ThenByDescending(c => catalog[c].Length).ToArray();
        int columns = (categories.Length + 1) / 2;
        float pitch = Mathf.Min(.14f, 1.14f / columns);
        for (int i = 0; i < categories.Length; i++)
        {
            var category = categories[i];
            int row = i / columns;
            int count = Mathf.Min(columns, categories.Length - row * columns);
            float x = (i % columns - (count - 1) * .5f) * pitch;
            var position = new Vector3(x, .145f + row * .095f, .173f - row * .043f);
            var key = ui.Button(root, $"{catalog[category].Length}\n{CategoryName(category)}",
                position, Quaternion.Euler(65,180,180), pitch * .91f, .092f, () => Show(category, 0));
            keys[category] = key.GetComponentInChildren<GorillaPressableButton>(true);
        }
        TextMeshPro sortLabel = null;
        string SortText() => newestFirst ? "NEWEST\nFIRST" : "OLDEST\nFIRST";
        var sortButton = ui.Button(root, SortText(), new Vector3(.697f,.192f,.152f),
            Quaternion.Euler(65,180,180), .2f, .117f, () =>
            {
                newestFirst = !newestFirst;
                sortLabel.text = SortText();
                SortCatalog();
                Show(selected, 0);
            });
        sortLabel = sortButton.GetComponentInChildren<TextMeshPro>(true);
        int itemCount = catalog.Where(pair => pair.Key != Rare && pair.Key != OG && pair.Key != Future).Sum(pair => pair.Value.Length);
        displayedBalance = CosmeticsController.instance.CurrencyBalance;
        string credit = "OVERSTOCKED V2.0.0 BY <color=#ff5959>p</color><color=#ff9014>o</color><color=#ffd500>o</color><color=#56ec37>p</color><color=#00d4ff>o</color><color=#638aff>o</color><color=#bc78ff>V</color><color=#ff58aa>R</color>";
        var flat = Quaternion.Euler(180f, 0f, 0f);
        Util.Trim(root, new Vector3(0,.491f,.069f), new Vector3(1.32f,.376f,.03f), ui.walnut);
        foreach (int side in new[] { -1, 1 })
            Util.Trim(root, new Vector3(.647f * side,.491f,.108f), new Vector3(.012f,.35f,.006f), ui.gold);
        board = new BoardText(root, ui, itemCount, credit);
        if (board.Ready) return;
        ui.Label(root, $"{itemCount:N0} COSMETICS", new Vector3(0,.373f,.11f), flat, 1.14f,.091f);
        balanceLabel = ui.Label(root, "", new Vector3(0,.465f,.11f), flat, 1.15f,.074f);
        balanceLabel.color = new Color32(255,193,81,255);
        pageLabel = ui.Label(root, "", new Vector3(0,.548f,.106f), flat, .93f,.063f);
        ui.Label(root, credit, new Vector3(0,.625f,.106f), flat, 1.21f,.067f);
    }
    private bool PreviewOnly(Item item) => selected == Rare || selected == OG || selected == Future || !item.canTryOn || owned.Contains(item.itemName)
        || bundled.Contains(item.itemName) || item.itemCategory == Category.None;

    private void Show(Category category, int delta)
    {
        selected = category;
        var items = catalog[category];
        int count = (items.Length + 2) / 3;
        pages.TryGetValue(category, out int page);
        pages[category] = page = (page + delta + count) % count;
        pageText = $"{CategoryName(category)}   {page + 1} / {count}";
        RefreshBoard();
        foreach (var pair in keys)
        {
            var key = pair.Value;
            key.unpressedMaterial = pair.Key == category ? ui.gold : ui.ivory;
            key.buttonRenderer.sharedMaterial = key.unpressedMaterial;
        }
        for (int i = 0; i < 3; i++)
        {
            var stand = stands[i];
            StoreController.instance.RemoveStandFromPlayFabIDDictionary(stand);
            outfits[i]?.Clear();
            outfits[i] = null;
            stand.StopAllCoroutines();
            stand.ClearCosmetics();
            int index = page * 3 + i;
            stand.gameObject.SetActive(index < items.Length);
            if (index >= items.Length) continue;
            var item = items[index];
            stand.thisCosmeticName = item.itemName;
            if (item.itemCategory == Category.Set || item.bundledItems?.Length > 0)
            {
                try
                {
                    var pieces = Outfit.Resolve(item, byId);
                    if (pieces.Count > 0)
                    {
                        outfits[i] = new Outfit();
                        outfits[i].Display(stand, pieces);
                    }
                    else Logger.LogWarning($"No wearable parts found for {item.itemName}");
                }
                catch (Exception error)
                {
                    Logger.LogWarning($"Bundle {item.itemName}: {error}");
                    outfits[i]?.Clear();
                    outfits[i] = null;
                    StoreController.instance.RemoveStandFromPlayFabIDDictionary(stand);
                }
            }
            if (outfits[i] == null) stand.SetStandType(item.itemCategory switch
            {
                Category.Hat or Category.Face or Category.Ears or Category.Nose or Category.Glasses
                    or Category.Eyes or Category.Mouth or Category.Hair or Category.FacialHair => Bust.GorillaHead,
                Category.Fur or Category.Set or Category.Tattoo => Bust.GorillaMannequin,
                Category.Pants => Bust.GorillaTorsoPost,
                Category.TagEffect => Bust.TagEffectDisplay,
                Category.Hoverboard or Category.Glider or Category.Collectable => Bust.Table,
                _ => Bust.GorillaTorso
            });
            var button = stand.AddToCartButton;
            bool preview = PreviewOnly(item);
            button.enabled = !preview;
            if (preview)
            {
                StoreController.instance.RemoveStandFromPlayFabIDDictionary(stand);
                var caption = owned.Contains(item.itemName) ? "OWNED" : "PREVIEW";
                var name = string.IsNullOrWhiteSpace(item.overrideDisplayName) ? item.itemName : item.overrideDisplayName;
                if (stand.slotPriceTextTMP) stand.slotPriceTextTMP.text = name;
                if (stand.slotPriceText) stand.slotPriceText.text = name;
                if (stand.addToCartTextTMP) stand.addToCartTextTMP.text = caption;
                if (stand.addToCartText) stand.addToCartText.text = caption;
                if (button.myTmpText) button.myTmpText.text = caption;
                if (button.buttonRenderer) button.buttonRenderer.sharedMaterial = ui.ivory;
                continue;
            }
            stand.InitializeCosmetic();
            stand.AddToCartButton.isOn = CosmeticsController.instance.currentCart.Contains(item);
            stand.AddToCartButton.UpdateColor();
        }
        RefreshPriceColors();
    }

    private void RefreshPriceColors()
    {
        var items = catalog[selected];
        int first = pages[selected] * stands.Length;
        for (int i = 0; i < stands.Length && first + i < items.Length; i++)
        {
            var stand = stands[i];
            if (!stand || !stand.gameObject.activeSelf) continue;
            Color32 color = PreviewOnly(items[first + i]) ? new Color32(62, 46, 86, 255)
                : items[first + i].cost <= displayedBalance
                ? new Color32(0, 110, 49, 255)
                : new Color32(185, 24, 32, 255);
            var price = stand.slotPriceTextTMP;
            if (price && price.transform.IsChildOf(stand.transform))
                price.color = color;
            var legacy = stand.slotPriceText;
            if (legacy && legacy.transform.IsChildOf(stand.transform))
                legacy.color = color;
        }
    }

    private void Awake() => SceneManager.sceneUnloaded += Unloaded;
    private void Unloaded(Scene scene)
    {
        if (scene.name == "City") Cleanup();
    }

    private void Cleanup()
    {
        foreach (var outfit in outfits) outfit?.Clear();
        Array.Clear(outfits, 0, outfits.Length);
        foreach (var stand in stands)
            if (!ReferenceEquals(stand, null) && StoreController.instance)
                StoreController.instance.RemoveStandFromPlayFabIDDictionary(stand);
        if (display) Destroy(display);
        if (clear) Destroy(clear);
        keys.Clear();
        board?.Dispose();
        board = null;
        ui?.Dispose();
        ui = null;
    }

    private void OnDestroy()
    {
        SceneManager.sceneUnloaded -= Unloaded;
        Cleanup();
    }
}






