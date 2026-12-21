using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace PocketTopo;

internal abstract class Element
{
	internal Element next;

	internal Drawing list;

	internal bool hidden;

	/// <summary>Removed by joining with another line ("Change" step); it is neither drawn nor saved.</summary>
	internal bool gone;

	/// <summary>Element saved in the file extension (text label), not in the list read by PocketTopo 1.372.</summary>
	internal virtual bool Extra => false;

	/// <summary>Pin to the survey; null until the sketch has been fitted to the data.</summary>
	internal SketchPin pin;

	/// <summary>The pin comes from this program version, so it must be saved in the file.</summary>
	internal bool pinned;

	/// <summary>Whether data changes have moved the element.</summary>
	internal virtual bool Moved => false;

	/// <summary>Fits the position to the current leg frame (list.frame).</summary>
	internal virtual void Sync(Drawing list)
	{
	}

	/// <summary>Pin of the original shape to the current survey; null when the element is not pinned.</summary>
	internal virtual SketchPin NewPin(Drawing list)
	{
		return null;
	}

	internal virtual void ChangePin(SketchPin pin)
	{
		this.pin = pin;
		pinned = true;
	}

	/// <summary>Leg frame to save in the file together with the original shape; null when the current one is enough.</summary>
	internal virtual SketchFrame OwnFrame => null;

	/// <summary>Legs were only added: the pin moves to the new frame, the old one is no longer needed.</summary>
	internal virtual void Rebase(SketchFrame old, SketchFrame now, FrameMap map)
	{
	}

	internal virtual void WritePin(FileWriter w, List<SketchFrame> frames)
	{
	}

	internal virtual SketchPin ReadPin(FileReader r, SketchFrame[] frames)
	{
		return null;
	}

	/// <summary>The element was undone or redone.</summary>
	internal virtual void Undone()
	{
	}

	internal virtual void Redone()
	{
	}

	internal abstract int Distance(int x, int y);

	internal abstract int Paint(Graphics g, Rectangle clip);

	internal abstract void Offset(int dx, int dy);

	internal abstract void Write(FileWriter w);

	internal abstract void Read(FileReader r);

	internal abstract void WriteDXF(DXFWriter w, int x0, int y0);

	internal abstract void WriteTherion(TextWriter w, int x0, int y0, int opt);

	internal virtual void WriteSvg(SvgWriter w, int x0, int y0)
	{
	}
}
