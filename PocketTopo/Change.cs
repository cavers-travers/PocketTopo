using System.Collections.Generic;
using System.Drawing;

namespace PocketTopo;

/// <summary>
/// Edit of lines or text labels (shape, colour, text, joining) as one step that can be undone.
/// Swaps the state of each line with the remembered one.
/// </summary>
internal class Change : Step
{
	internal class State
	{
		internal SketchPin pin;

		internal Pen pen;

		internal string text;

		internal bool gone;
	}

	private readonly List<Polygon> targets = new List<Polygon>();

	private readonly List<State> states = new List<State>();

	internal static void AddNew(Drawing list, List<Polygon> targets, List<State> states)
	{
		Change change = new Change();
		change.targets.AddRange(targets);
		change.states.AddRange(states);
		list.Add(change);
		change.Swap();
	}

	internal static void AddNew(Drawing list, Polygon target, State state)
	{
		AddNew(list, new List<Polygon> { target }, new List<State> { state });
	}

	/// <summary>New line shape, pinned to the same leg as before.</summary>
	internal static State Shape(Drawing list, Polygon line, Point[] points)
	{
		State state = line.GetState();
		int leg = (line.leg >= 0 && line.leg < list.frame.legs.Length) ? line.leg : list.frame.Nearest(points);
		state.pin = new SketchPin(points, list.frame, leg, line.pin != null && line.pin.manual);
		return state;
	}

	private void Swap()
	{
		for (int i = 0; i < targets.Count; i++)
		{
			State old = targets[i].GetState();
			targets[i].SetState(states[i], list);
			states[i] = old;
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
