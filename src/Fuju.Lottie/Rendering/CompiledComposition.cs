using Fuju.Lottie.Model;

namespace Fuju.Lottie.Rendering;

/// <summary>
/// A composition prepared once for evaluation: parents, track mattes, precompositions and images resolved to indices,
/// and each shape layer's contents turned into a program the evaluator runs per frame.
/// </summary>
internal sealed class CompiledComposition
{
    public CompiledLayer[] Layers { get; private set; } = [];

    /// <summary>Compiles the animation and every precomposition it uses (each once, however often it is used).</summary>
    public static CompiledComposition Compile(CompositionModel model)
    {
        Dictionary<string, CompiledComposition> precomps = new(StringComparer.Ordinal);
        Dictionary<string, PrecompositionAsset> assets = new(StringComparer.Ordinal);
        foreach (PrecompositionAsset asset in model.Precompositions)
            assets.TryAdd(asset.Id, asset);
        Dictionary<string, int> images = new(StringComparer.Ordinal);
        for (int i = 0; i < model.Images.Length; i++)
            images.TryAdd(model.Images[i].Id, i);
        HashSet<string> compiling = new(StringComparer.Ordinal);
        CompiledComposition root = new();
        root.Fill(model.Layers, model, assets, precomps, images, compiling);
        return root;
    }

    private void Fill(LayerModel[] layers, CompositionModel model, Dictionary<string, PrecompositionAsset> assets,
        Dictionary<string, CompiledComposition> precomps, Dictionary<string, int> images, HashSet<string> compiling)
    {
        CompiledLayer[] compiled = new CompiledLayer[layers.Length];
        Dictionary<int, int> byIndex = [];
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i].Index is { } ind)
                byIndex.TryAdd(ind, i);
        }

        for (int i = 0; i < layers.Length; i++)
        {
            LayerModel layer = layers[i];
            CompiledLayer c = new() { Model = layer };
            if (layer.Parent is { } parent && byIndex.TryGetValue(parent, out int p) && p != i)
                c.ParentSlot = p;
            if (layer.MatteMode != MatteMode.None)
            {
                // The matte is the layer named by tp, or, in the older form, the layer just above.
                if (layer.MatteParent is { } tp)
                    c.MatteSlot = byIndex.TryGetValue(tp, out int m) && m != i ? m : -1;
                else
                    c.MatteSlot = i > 0 ? i - 1 : -1;
            }

            switch (layer.Kind)
            {
                case LayerKind.Precomposition when layer.ReferenceId is { } id && assets.TryGetValue(id, out PrecompositionAsset? asset):
                    CompiledComposition? inner = null; // Null for a precomposition that contains itself, at any depth.
                    if (!compiling.Contains(id) && !precomps.TryGetValue(id, out inner))
                    {
                        compiling.Add(id);
                        inner = new CompiledComposition();
                        inner.Fill(asset.Layers, model, assets, precomps, images, compiling);
                        precomps[id] = inner;
                        compiling.Remove(id);
                    }

                    c.Precomposition = inner;
                    break;
                case LayerKind.Image when layer.ReferenceId is { } id && images.TryGetValue(id, out int image):
                    c.ImageSlot = image;
                    c.ImageSize = new Vector2(model.Images[image].Width, model.Images[image].Height);
                    break;
                case LayerKind.Shape:
                    c.Shapes = ShapeProgram.Compile(layer.Shapes);
                    break;
                case LayerKind.Text when layer.Text is { } text:
                    c.Glyphs = TextGlyphs.Compile(model, text);
                    break;
            }

            compiled[i] = c;
        }

        Layers = compiled;
    }
}

/// <summary>A layer prepared for evaluation.</summary>
internal sealed class CompiledLayer
{
    public LayerModel Model { get; init; } = null!;

    /// <summary>The parent's place in the same composition, or -1.</summary>
    public int ParentSlot { get; set; } = -1;

    /// <summary>The track matte's place in the same composition, or -1 for none (or one that is missing).</summary>
    public int MatteSlot { get; set; } = -1;

    public CompiledComposition? Precomposition { get; set; }

    public int ImageSlot { get; set; } = -1;

    public Vector2 ImageSize { get; set; }

    public ShapeNode[]? Shapes { get; set; }

    public TextGlyphs? Glyphs { get; set; }
}

/// <summary>A step of a shape program.</summary>
internal abstract class ShapeNode;

internal sealed class GeometryNode(GeometryShape shape) : ShapeNode
{
    public GeometryShape Shape { get; } = shape;
}

internal sealed class GroupNode(TransformModel? transform, ShapeNode[] items) : ShapeNode
{
    public TransformModel? Transform { get; } = transform;
    public ShapeNode[] Items { get; } = items;
}

/// <summary>A repeater and the items before it in its group, which it copies.</summary>
internal sealed class RepeaterNode(RepeaterShape repeater, ShapeNode[] items) : ShapeNode
{
    public RepeaterShape Repeater { get; } = repeater;
    public ShapeNode[] Items { get; } = items;
}

internal sealed class PaintNode(PaintShape paint) : ShapeNode
{
    public PaintShape Paint { get; } = paint;
}

internal sealed class ModifierNode(ModifierShape modifier) : ShapeNode
{
    public ModifierShape Modifier { get; } = modifier;
}

/// <summary>Turns a shape layer's contents into the program the evaluator runs: hidden items dropped, repeaters wrapping what they copy.</summary>
internal static class ShapeProgram
{
    public static ShapeNode[] Compile(ShapeItem[] items)
    {
        List<ShapeNode> nodes = [];
        foreach (ShapeItem item in items)
        {
            if (item.Hidden)
                continue;
            switch (item)
            {
                case GroupShape group:
                    nodes.Add(new GroupNode(group.Transform, Compile(group.Items)));
                    break;
                case GeometryShape geometry:
                    nodes.Add(new GeometryNode(geometry));
                    break;
                case NoStyleShape:
                    break;
                case PaintShape paint:
                    nodes.Add(new PaintNode(paint));
                    break;
                case ModifierShape modifier:
                    nodes.Add(new ModifierNode(modifier));
                    break;
                case RepeaterShape repeater:
                    ShapeNode[] copied = [.. nodes];
                    nodes.Clear();
                    nodes.Add(new RepeaterNode(repeater, copied));
                    break;
            }
        }

        return [.. nodes];
    }
}
