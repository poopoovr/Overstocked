using System;
using GorillaNetworking.Store;
using TMPro;
using UnityEngine;

namespace Overstocked;

internal sealed class Util
{
    private readonly GorillaPressableButton template;
    private readonly TMP_FontAsset font;
    public readonly Material ivory, gold, walnut, mint;

    private Material Tint(Color color)
    {
        var shader = Shader.Find("Unlit/Color");
        if (!shader) shader = Shader.Find("Sprites/Default");
        var mat = shader ? new Material(shader) : new Material(template.unpressedMaterial);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        return mat;
    }

    public void Dispose()
    {
        foreach (var m in new[] { ivory, gold, walnut, mint }) UnityEngine.Object.Destroy(m);
    }

    public static void Trim(Transform parent, Vector3 position, Vector3 size, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = "Trim";
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;
        part.GetComponent<Collider>().enabled = false;
        part.GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    public Util(DynamicCosmeticStand stand)
    {
        template = stand.AddToCartButton;
        ivory = Tint(new Color32(239, 215, 171, 255));
        gold = Tint(new Color32(255, 168, 53, 255));
        walnut = Tint(new Color32(60, 37, 32, 255));
        mint = Tint(new Color32(107, 226, 179, 255));
        var text = stand.slotPriceTextTMP ?? template.myTmpText;
        font = text ? text.font : TMP_Settings.defaultFontAsset;
    }

    public TextMeshPro Label(Transform parent, string value, Vector3 position, Quaternion rotation,
        float width, float height)
    {
        var label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshPro>();
        label.transform.SetParent(parent, false);
        label.transform.localPosition = position;
        label.transform.localRotation = rotation;
        label.transform.localScale = Vector3.one * .01f;
        label.rectTransform.sizeDelta = new Vector2(width, height) * 100;
        label.font = font;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 1;
        label.fontSizeMax = 120;
        label.color = new Color(1f,.91f,.73f);
        label.text = value;
        return label;
    }

    private static System.Collections.IEnumerator Flash(GorillaPressableButton button)
    {
        button.buttonRenderer.sharedMaterial = button.pressedMaterial;
        yield return new WaitForSecondsRealtime(.16f);
        button.buttonRenderer.sharedMaterial = button.unpressedMaterial;
    }

    public GameObject Button(Transform parent, string value, Vector3 position, Quaternion rotation,
        float width, float height, Action action)
    {
        var obj = new GameObject("Overstocked " + value);
        obj.SetActive(false);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = position;
        obj.transform.localRotation = rotation;
        var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plate.transform.SetParent(obj.transform, false);
        plate.transform.localScale = new Vector3(width, height, .018f);
        plate.layer = template.gameObject.layer;
        plate.GetComponent<BoxCollider>().isTrigger = true;
        var button = plate.AddComponent<GorillaPressableButton>();
        button.buttonRenderer = plate.GetComponent<MeshRenderer>();
        button.unpressedMaterial = ivory;
        button.pressedMaterial = mint;
        button.buttonRenderer.sharedMaterial = ivory;
        Trim(obj.transform, new Vector3(0,0,.009f), new Vector3(width+.006f,height+.006f,.016f), walnut);
        button.onPressed += (_, _) =>
        {
            action();
            if (button) button.StartCoroutine(Flash(button));
        };
        var label = Label(obj.transform, value, new Vector3(0,0,-.0105f), Quaternion.identity,
            width * .91f, height * .73f);
        label.color = new Color(.16f,.12f,.08f);
        obj.SetActive(true);
        return obj;
    }
}


