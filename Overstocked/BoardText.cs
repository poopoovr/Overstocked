using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Overstocked;

internal sealed class BoardText
{
    private const float Width = 1.32f, Height = .376f;
    private readonly Camera camera;
    private readonly RenderTexture surface;
    private readonly Material material;
    private readonly TextMeshPro[] lines;
    private readonly Mesh mesh;
    private readonly GameObject studio;
    private bool dirty = true;

    public BoardText(Transform root, Util ui, int count, string credit)
    {
        var shader = Shader.Find("Unlit/Texture");
        if (!shader || !shader.isSupported) shader = Shader.Find("Sprites/Default");
        if (!shader || !shader.isSupported) return;
        studio = new GameObject("Overstocked print");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(studio, root.gameObject.scene);
        studio.transform.localPosition = new Vector3(0, -100, 0);
        studio.SetActive(false);
        var cam = new GameObject("Board camera");
        cam.transform.SetParent(studio.transform, false);
        cam.transform.localPosition = Vector3.back * 2;
        camera = cam.AddComponent<Camera>();
        camera.enabled = false;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.orthographic = true;
        camera.orthographicSize = Height / 2;
        camera.aspect = Width / Height;
        camera.nearClipPlane = 1.8f;
        camera.farClipPlane = 2.2f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(60,37,32,255);
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.useOcclusionCulling = false;
        camera.cullingMask = 1 << 30;
        surface = new RenderTexture(1320,376,16,RenderTextureFormat.ARGB32)
        {
            name = "Overstocked sign", useMipMap = true, autoGenerateMips = true,
            filterMode = FilterMode.Trilinear, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp
        };
        camera.targetTexture = surface;
        lines = new[]
        {
            ui.Label(studio.transform, $"{count:N0} COSMETICS", new Vector3(0,.118f,0), Quaternion.identity,1.14f,.091f),
            ui.Label(studio.transform, "", new Vector3(0,.026f,0), Quaternion.identity,1.15f,.074f),
            ui.Label(studio.transform, "", new Vector3(0,-.057f,0), Quaternion.identity,.93f,.063f),
            ui.Label(studio.transform, credit, new Vector3(0,-.134f,0), Quaternion.identity,1.21f,.067f)
        };
        lines[1].color = new Color32(255,193,81,255);
        foreach (var line in lines) line.gameObject.layer = 30;

        var face = new GameObject("Overstocked board", typeof(MeshFilter), typeof(MeshRenderer));
        face.transform.SetParent(root,false);
        face.transform.localPosition = new Vector3(0,.491f,.106f);
        float w = Width/2, h = Height/2;
        mesh = new Mesh { name = "Board face" };
        mesh.vertices = new[]{new Vector3(-w,-h,0),new Vector3(w,-h,0),new Vector3(w,h,0),new Vector3(-w,h,0)};
        mesh.uv = new[]{Vector2.up, Vector2.one, Vector2.right, Vector2.zero};
        mesh.colors = new[]{Color.white,Color.white,Color.white,Color.white};
        mesh.triangles = new[]{0,1,2,0,2,3};
        mesh.bounds = new Bounds(Vector3.zero,new Vector3(Width,Height,.08f));
        face.GetComponent<MeshFilter>().sharedMesh = mesh;
        material = new Material(shader) { mainTexture = surface };
        var renderer = face.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.allowOcclusionWhenDynamic = false;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    public bool Ready => camera && material;

    public void Set(string balance, string page)
    {
        if (lines[1].text == balance && lines[2].text == page) return;
        lines[1].text = balance;
        lines[2].text = page;
        dirty = true;
    }

    public void Refresh()
    {
        if (!Ready || (!dirty && surface.IsCreated())) return;
        studio.SetActive(true);
        try
        {
            foreach (var line in lines) line.ForceMeshUpdate(true,true);
            camera.Render();
            dirty = false;
        }
        finally { studio.SetActive(false); }
    }

    public void Dispose()
    {
        if (camera) camera.targetTexture = null;
        if (surface) { surface.Release(); Object.Destroy(surface); }
        if (material) Object.Destroy(material);
        if (mesh) Object.Destroy(mesh);
        if (studio) Object.Destroy(studio);
    }
}

