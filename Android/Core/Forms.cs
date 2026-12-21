// Replacement for the part of System.Windows.Forms used by the program core.
using System.Collections;
using System.Drawing;

namespace System.Windows.Forms
{
	public class BindingSource : IEnumerable
	{
		private readonly ArrayList list = new ArrayList();

		public int Position { get; set; }

		public bool RaiseListChangedEvents { get; set; } = true;

		/// <summary>The table contents changed.</summary>
		public event EventHandler Changed;

		public int Count => list.Count;

		public object this[int i]
		{
			get => list[i];
			set
			{
				list[i] = value;
				Raise();
			}
		}

		private void Raise()
		{
			if (RaiseListChangedEvents)
			{
				Changed?.Invoke(this, EventArgs.Empty);
			}
		}

		public int Add(object o)
		{
			int num = list.Add(o);
			Raise();
			return num;
		}

		public void Insert(int i, object o)
		{
			list.Insert(i, o);
			Raise();
		}

		public void RemoveAt(int i)
		{
			list.RemoveAt(i);
			Raise();
		}

		public void Clear()
		{
			list.Clear();
			Raise();
		}

		public void ResetItem(int i)
		{
			Raise();
		}

		public void ResetBindings(bool metadataChanged)
		{
			Raise();
		}

		public IEnumerator GetEnumerator()
		{
			return list.GetEnumerator();
		}
	}

	public class MouseEventArgs : EventArgs
	{
		public int X { get; }

		public int Y { get; }

		public MouseEventArgs(int x, int y)
		{
			X = x;
			Y = y;
		}
	}

	public class PaintEventArgs : EventArgs
	{
	}

	/// <summary>Drawing area without its own window; the Android view passes it the size and touches.</summary>
	public class Control
	{
		public int Width { get; set; } = 1;

		public int Height { get; set; } = 1;

		public event EventHandler Invalidated;

		public void Invalidate()
		{
			Invalidated?.Invoke(this, EventArgs.Empty);
		}

		public void Invalidate(Rectangle r)
		{
			Invalidate();
		}

		protected virtual void OnMouseDown(MouseEventArgs a)
		{
		}

		protected virtual void OnMouseMove(MouseEventArgs a)
		{
		}

		protected virtual void OnMouseUp(MouseEventArgs a)
		{
		}

		protected virtual void OnPaintBackground(PaintEventArgs a)
		{
		}

		public void Down(int x, int y)
		{
			OnMouseDown(new MouseEventArgs(x, y));
		}

		public void Move(int x, int y)
		{
			OnMouseMove(new MouseEventArgs(x, y));
		}

		public void Up(int x, int y)
		{
			OnMouseUp(new MouseEventArgs(x, y));
		}
	}

	public static class Cursors
	{
		public static readonly object WaitCursor = new object();
	}

	public static class Cursor
	{
		public static object Current { get; set; }
	}

	public class MenuItem
	{
		public string Text { get; set; }

		public ArrayList MenuItems { get; } = new ArrayList();

		public event EventHandler Click;

		public void PerformClick()
		{
			Click?.Invoke(this, EventArgs.Empty);
		}
	}

	public enum DialogResult
	{
		OK = 1,
		Cancel
	}

	/// <summary>
	/// On Android a selection window cannot pause the program, so the file is chosen
	/// beforehand and stores it in Chosen.
	/// </summary>
	public abstract class FileDialog
	{
		public static string Chosen;

		public string FileName { get; set; }

		public string Filter { get; set; }

		public DialogResult ShowDialog()
		{
			if (Chosen == null)
			{
				return DialogResult.Cancel;
			}
			FileName = Chosen;
			Chosen = null;
			return DialogResult.OK;
		}
	}

	public class SaveFileDialog : FileDialog
	{
	}

	public class OpenFileDialog : FileDialog
	{
	}
}
