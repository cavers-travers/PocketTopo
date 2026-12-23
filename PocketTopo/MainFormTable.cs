using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Collapsible shot table (PC): the grid shows a list of lines instead of every row; a collapsed
/// line stands for repeated shots of one leg (averaged) or splays of one station. Row numbers of
/// the grid are turned into rows of the survey with DataRow, and back with GridRow.
/// </summary>
internal partial class MainForm
{
	/// <summary>Context menu point hit in the shot table, with the row of the survey (not of the grid).</summary>
	private struct GridHit
	{
		internal int Row;

		internal int Column;

		internal DataGrid.HitTestType Type;
	}

	private readonly TableRows tableRows = new TableRows();

	/// <summary>Lines of the grid when rows are collapsed; null - the grid shows the survey itself.</summary>
	private BindingSource tableView;

	private MenuItem collapseItem;

	private MenuItem[] modeItems;

	private int collapseStart = -1;

	/// <summary>Rebuilding now; a change meanwhile (e.g. a cell saved) asks for one more.</summary>
	private bool building;

	private bool buildAgain;

	private GridHit Hit()
	{
		DataGrid.HitTestInfo hit = dataGrid.HitTest(contextPos.X, contextPos.Y);
		return new GridHit
		{
			Row = DataRow(hit.Row),
			Column = hit.Column,
			Type = hit.Type
		};
	}

	/// <summary>Row of the survey shown in line "line" of the grid.</summary>
	private int DataRow(int line)
	{
		return (tableView == null) ? line : tableRows.DataRowOf(line);
	}

	/// <summary>Line of the grid that shows row "row" of the survey.</summary>
	private int GridRow(int row)
	{
		if (tableView == null || row < 0)
		{
			return row;
		}
		return (row >= database.Count) ? (tableRows.Count + row - database.Count) : tableRows.PositionOf(row);
	}

	private bool Collapsed(int line)
	{
		return tableView != null && tableRows.IsCollapsed(line);
	}

	/// <summary>Data of the grid being edited (the survey, not the list of lines).</summary>
	private BindingSource GridData => (activeGrid == dataGrid) ? database : references;

	/// <summary>Row of the survey of the edited cell.</summary>
	private int EditRow => (activeGrid == dataGrid) ? DataRow(activeCell.RowNumber) : activeCell.RowNumber;

	private void AddTableModes()
	{
		TableRows.Mark = "► ";
		tableRows.mode = (TableRows.Mode)Config.tableMode;
		string[] names = new string[3]
		{
			L("Tabela: pokaż wszystko", "Table: show all"),
			L("Tabela: zwiń powtórzone pomiary", "Table: collapse repeated shots"),
			L("Tabela: zwiń pomiary i domiary", "Table: collapse shots and splays")
		};
		modeItems = new MenuItem[names.Length];
		collapseItem = new MenuItem(L("Zwiń tę grupę", "Collapse this group"));
		collapseItem.Click += delegate
		{
			if (collapseStart >= 0 && collapseStart < database.Count)
			{
				tableRows.expanded.Remove((Station)database[collapseStart]);
				RebuildTable(DataRow(dataGrid.CurrentCell.RowNumber));
			}
		};
		// At the top of the menu.
		dataContextMenu.MenuItems.Add(0, collapseItem);
		for (int i = 0; i < names.Length; i++)
		{
			TableRows.Mode mode = (TableRows.Mode)i;
			MenuItem item = new MenuItem(names[i]);
			item.RadioCheck = true;
			item.Click += delegate
			{
				SetTableMode(mode);
			};
			modeItems[i] = item;
			dataContextMenu.MenuItems.Add(i + 1, item);
		}
		dataContextMenu.MenuItems.Add(names.Length + 1, new MenuItem("-"));
		dataContextMenu.Popup += delegate
		{
			for (int i = 0; i < modeItems.Length; i++)
			{
				modeItems[i].Checked = (int)tableRows.mode == i;
			}
			int row = Hit().Row;
			collapseStart = (tableView != null && row >= 0 && row < database.Count) ? tableRows.GroupStart(database, row) : -1;
			collapseItem.Visible = collapseStart >= 0 && tableRows.expanded.Contains((Station)database[collapseStart]);
		};
		dataGrid.MouseDown += delegate(object sender, MouseEventArgs e)
		{
			// A click on a collapsed line (►) expands its group (the menu collapses it again).
			// MouseDown, because a click in the current cell goes to its text box, not to the grid.
			if (e.Button != MouseButtons.Left || tableView == null)
			{
				return;
			}
			DataGrid.HitTestInfo hit = dataGrid.HitTest(e.X, e.Y);
			if (Collapsed(hit.Row))
			{
				int first = tableRows.DataRowOf(hit.Row);
				tableRows.expanded.Add((Station)database[first]);
				BeginInvoke((MethodInvoker)delegate
				{
					RebuildTable(first);
				});
			}
		};
		// The text boxes of the cells had the Windows menu (reading order, Unicode control characters,
		// IME): the table menu is more useful there.
		foreach (DataGridColumnStyle column in dataGrid.TableStyles[0].GridColumnStyles)
		{
			if (column is DataGridTextBoxColumn text)
			{
				text.TextBox.ContextMenu = dataContextMenu;
			}
		}
		foreach (DataGridColumnStyle column in dataGridRef.TableStyles[0].GridColumnStyles)
		{
			if (column is DataGridTextBoxColumn text)
			{
				text.TextBox.ContextMenu = refContextMenu;
			}
		}
		database.ListChanged += delegate
		{
			if (tableView != null)
			{
				RebuildTable(-1);
			}
		};
		if (tableRows.mode != TableRows.Mode.All)
		{
			SetTableMode(tableRows.mode);
		}
	}

	/// <summary>Widths of the table columns fitted to the longest text (after a file is opened).</summary>
	private void FitColumns()
	{
		FitColumns(dataGrid, database, TableRows.Mark);
		FitColumns(dataGridRef, references, "");
	}

	private static void FitColumns(DataGrid grid, BindingSource data, string mark)
	{
		if (grid.TableStyles.Count == 0 || data.Count == 0)
		{
			return;
		}
		PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(data[0]);
		using Graphics g = grid.CreateGraphics();
		foreach (DataGridColumnStyle column in grid.TableStyles[0].GridColumnStyles)
		{
			PropertyDescriptor property = properties.Find(column.MappingName, ignoreCase: false);
			if (property == null || column.Width <= 0)
			{
				continue;
			}
			// Only the longest texts are measured (digits have equal widths).
			string[] texts = new string[data.Count];
			int longest = 0;
			for (int i = 0; i < texts.Length; i++)
			{
				texts[i] = (property.GetValue(data[i]) as string) ?? "";
				longest = Math.Max(longest, texts[i].Length);
			}
			int width = TextRenderer.MeasureText(g, column.HeaderText ?? "", grid.HeaderFont).Width;
			foreach (string text in texts)
			{
				if (text.Length >= longest - 2 && text != "")
				{
					width = Math.Max(width, TextRenderer.MeasureText(g, text, grid.Font).Width);
				}
			}
			if (column.MappingName == "From" && mark != "")
			{
				// Room for the mark of a collapsed line.
				width += TextRenderer.MeasureText(g, mark, grid.Font).Width;
			}
			column.Width = width + 8;
		}
	}

	private void SetTableMode(TableRows.Mode mode)
	{
		if (activeGrid != null)
		{
			// At start (saved mode) the menus do not exist yet - and nothing is edited.
			CloseGridEdit(save: true);
		}
		int row = DataRow(dataGrid.CurrentCell.RowNumber);
		int col = dataGrid.CurrentCell.ColumnNumber;
		Config.tableMode = (int)mode;
		tableRows.mode = mode;
		tableRows.expanded.Clear();
		if (mode == TableRows.Mode.All)
		{
			tableView = null;
			TableRows.Shown = null;
			dataGrid.DataSource = database;
		}
		else
		{
			if (tableView == null)
			{
				tableView = new BindingSource();
				tableView.AllowNew = false;
				tableView.DataSource = new List<Station>();
				TableRows.Shown = tableRows;
				dataGrid.DataSource = tableView;
			}
			RebuildTable(-1);
		}
		Select(row, col);
	}

	/// <summary>Groups the rows again; row "row" of the survey (-1: the same line) becomes current.</summary>
	private void RebuildTable(int row)
	{
		if (building)
		{
			buildAgain = true;
			return;
		}
		building = true;
		try
		{
			do
			{
				buildAgain = false;
				Rebuild(row);
				row = -1;
			}
			while (buildAgain);
		}
		finally
		{
			building = false;
		}
	}

	private void Rebuild(int row)
	{
		List<Station> list = (List<Station>)tableView.DataSource;
		int line = dataGrid.CurrentCell.RowNumber;
		int col = dataGrid.CurrentCell.ColumnNumber;
		tableRows.Build(database);
		list.Clear();
		for (int i = 0; i < tableRows.Count; i++)
		{
			list.Add((Station)database[tableRows[i].First]);
		}
		tableView.ResetBindings(metadataChanged: false);
		if (row >= 0)
		{
			Select(row, col);
		}
		else if (list.Count > 0)
		{
			try
			{
				dataGrid.CurrentCell = new DataGridCell(System.Math.Min(line, list.Count - 1), col);
			}
			catch
			{
			}
		}
		dataGrid.Invalidate();
	}

	private void Select(int row, int col)
	{
		if (row < 0 || database.Count == 0)
		{
			return;
		}
		try
		{
			dataGrid.CurrentCell = new DataGridCell(GridRow(System.Math.Min(row, database.Count - 1)), col);
		}
		catch
		{
		}
	}
}
