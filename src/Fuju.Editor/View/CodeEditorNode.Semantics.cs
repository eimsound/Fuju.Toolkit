using Fuju.Accessibility;

namespace Fuju.Editor;

/// <summary>What assistive technology sees: a multi-line text input with its text, its selection and whether it is read-only.</summary>
public sealed partial class CodeEditorNode
{
    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.MultilineTextInput;

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics)
    {
        EditorSelection s = _model.Primary;
        semantics.RoleDescription(EditorStrings.Current.RoleDescription)
            .Value(SemanticValue())
            .TextSelection(s.Anchor, s.Caret)
            .ReadOnly(IsReadOnly);
        semantics.Actions(IsReadOnly
            ? SemanticActions.SetTextSelection
            : SemanticActions.SetTextSelection | SemanticActions.SetValue | SemanticActions.ReplaceSelectedText);
    }

    private string? _semanticText;
    private CodeDocument? _semanticDocument;
    private int _semanticVersion = -1;

    /// <summary>
    /// The text as assistive technology reads it: the whole document, copied once for each version of it (the core keeps
    /// the way a text input reports its text by ranges, <c>SemanticTextLayout</c>, internal).
    /// </summary>
    private string SemanticValue()
    {
        CodeDocument document = _model.Document;
        int version = document.VersionUntracked;
        if (_semanticText is null || version != _semanticVersion || !ReferenceEquals(document, _semanticDocument))
        {
            _semanticText = document.Rope.ToString();
            _semanticVersion = version;
            _semanticDocument = document;
        }

        return _semanticText;
    }

    /// <inheritdoc/>
    protected override bool PerformSemanticAction(in SemanticActionRequest request)
    {
        switch (request.Action)
        {
            case SemanticAction.SetTextSelection:
                Select(request.SelectionAnchor, request.SelectionFocus);
                return true;
            case SemanticAction.SetValue when !IsReadOnly && request.Text is { } text:
                _model.Replace(0, _model.Document.Rope.Length, text, selectAfter: true);
                return true;
            case SemanticAction.ReplaceSelectedText when !IsReadOnly && request.Text is { } text:
                EditorSelection s = _model.Primary;
                _model.Replace(s.Start, s.End, text, selectAfter: true);
                RevealCaret();
                return true;
            default:
                return base.PerformSemanticAction(request);
        }
    }
}
