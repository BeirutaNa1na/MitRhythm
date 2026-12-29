namespace MitRhythm.UI;

/// <summary>
/// MitRhythm's page section: no box, a heading in the game's text font with a rule
/// running to the right edge, and the content indented beside a thin accent rail.
/// </summary>
internal readonly struct UiSection : IDisposable
{
	private readonly float _railX;
	private readonly float _top;
	private readonly float _indent;

	private UiSection(float railX, float top, float indent)
	{
		_railX = railX;
		_top = top;
		_indent = indent;
	}

	/// <summary>Starts a section; dispose it to end. The icon is ignored (text-only headings); kept so callers need no change.</summary>
	public static UiSection Begin(string id, string title, FontAwesomeIcon icon = FontAwesomeIcon.None)
	{
		var s = Ui.Scheme;
		var dl = ImGui.GetWindowDrawList();
		var start = ImGui.GetCursorScreenPos();
		var width = ImGui.GetContentRegionAvail().X;
		var x = start.X;

		ImGui.PushID(id);

		// In the text font and colour: the thin title font in the accent colour was hard to read.
		var font = Ui.SectionHeading;
		ImGui.PushFont(font);
		var headSize = ImGui.CalcTextSize(title);
		dl.AddText(new Vector2(x, start.Y), Ui.U32(s.OnSurface), title);
		ImGui.PopFont();
		var ruleY = start.Y + (headSize.Y * 0.5f);
		var ruleStart = x + headSize.X + Ui.Space2;
		if (ruleStart < start.X + width)
		{
			dl.AddLine(new Vector2(ruleStart, ruleY), new Vector2(start.X + width, ruleY), Ui.U32(s.OutlineVariant, 0.6f), 1f * Ui.Scale);
		}

		ImGui.Dummy(new Vector2(width, headSize.Y + Ui.Space2));

		var indent = Ui.Space3;
		ImGui.Indent(indent);
		return new UiSection(start.X + (2f * Ui.Scale), ImGui.GetCursorScreenPos().Y, indent);
	}

	public void Dispose()
	{
		var bottom = ImGui.GetCursorScreenPos().Y - Ui.Space1;
		ImGui.Unindent(_indent);
		if (bottom > _top)
		{
			ImGui.GetWindowDrawList().AddLine(new Vector2(_railX, _top), new Vector2(_railX, bottom),
				Ui.U32(Ui.Scheme.Primary, 0.35f), 2f * Ui.Scale);
		}

		ImGui.PopID();
		ImGui.Dummy(new Vector2(0f, Ui.Space1));
	}
}
