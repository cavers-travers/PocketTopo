using System.Collections.Generic;

namespace PocketTopo;

/// <summary>Pin change as a step in the sketch list, so it can be undone. Draws nothing.</summary>
internal class Repin : Step
{
	private readonly List<Element> targets = new List<Element>();

	private readonly List<SketchPin> pins = new List<SketchPin>();

	/// <summary>Pins the line to the leg chosen by the user; the line stays in place.</summary>
	internal static void AddNew(Drawing list, Polygon line, int leg)
	{
		Repin repin = new Repin();
		repin.targets.Add(line);
		repin.pins.Add(new SketchPin(line.Points, list.frame, leg, manual: true));
		list.Add(repin);
		repin.Swap();
	}

	/// <summary>
	/// The whole sketch returns to its shape before the data changes and is pinned again to the current survey.
	/// Needed when an old sketch already matched the survey after a change, e.g. after loop adjustment.
	/// </summary>
	internal static void AddAll(Drawing list)
	{
		list.Sync();
		Repin repin = new Repin();
		foreach (Element element in list.Visible())
		{
			SketchPin pin = element.NewPin(list);
			if (pin != null)
			{
				repin.targets.Add(element);
				repin.pins.Add(pin);
			}
		}
		if (repin.targets.Count > 0)
		{
			list.Add(repin);
			repin.Swap();
		}
	}

	private void Swap()
	{
		for (int i = 0; i < targets.Count; i++)
		{
			SketchPin pin = targets[i].pin;
			targets[i].ChangePin(pins[i]);
			pins[i] = pin;
			targets[i].Sync(list);
		}
		list.mapping.ctrl.Invalidate();
	}

	internal override void Undone()
	{
		Swap();
	}

	internal override void Redone()
	{
		Swap();
	}

}
