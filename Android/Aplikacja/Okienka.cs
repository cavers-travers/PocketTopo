using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Android.App;
using Android.Content;
using Android.Text;
using Android.Views;
using Android.Widget;

namespace PocketTopo;

/// <summary>Okna dialogowe: listy polecen, wybor pliku, komorka tabeli i tura.</summary>
internal static partial class Dialogs
{
	internal record Command(string Text, Action Action, bool Enabled = true);

	private static string CancelText => L.T("Anuluj", "Cancel");

	internal static int Dp(Context context, float v)
	{
		return (int)(v * context.Resources.DisplayMetrics.Density + 0.5f);
	}

	internal static void Message(Context context, string text)
	{
		new AlertDialog.Builder(context).SetMessage(text).SetPositiveButton("OK", (EventHandler<DialogClickEventArgs>)null).Show();
	}

	internal static void Ask(Context context, string text, string yes, Action action)
	{
		new AlertDialog.Builder(context).SetMessage(text).SetPositiveButton(yes, delegate
		{
			action();
		}).SetNegativeButton(CancelText, (EventHandler<DialogClickEventArgs>)null).Show();
	}

	/// <summary>Lista polecen; niedostepne sa pomijane.</summary>
	internal static void Menu(Context context, string title, params Command[] commands)
	{
		Command[] list = commands.Where(c => c != null && c.Enabled).ToArray();
		new AlertDialog.Builder(context).SetTitle(title).SetItems(list.Select(c => c.Text).ToArray(), (object s, DialogClickEventArgs e) =>
		{
			list[e.Which].Action();
		}).Show();
	}

	private static LinearLayout Column(Context context)
	{
		LinearLayout layout = new LinearLayout(context);
		layout.Orientation = Orientation.Vertical;
		layout.SetPadding(Dp(context, 20), Dp(context, 8), Dp(context, 20), 0);
		return layout;
	}

	/// <summary>Klawiatura numeryczna z kropka, przecinkiem i minusem, niezaleznie od jezyka telefonu.</summary>
	private static void Numeric(EditText edit, string extra)
	{
		edit.KeyListener = Android.Text.Method.DigitsKeyListener.GetInstance("0123456789.,-/ " + extra);
		edit.SetRawInputType(InputTypes.ClassPhone);
	}

	private static EditText Field(LinearLayout layout, string label, string value, bool numeric)
	{
		TextView view = new TextView(layout.Context);
		view.Text = label;
		layout.AddView(view);
		EditText edit = new EditText(layout.Context);
		edit.InputType = InputTypes.ClassText | InputTypes.TextFlagCapSentences;
		if (numeric)
		{
			Numeric(edit, "auto");
		}
		edit.SetSingleLine(true);
		edit.Text = value;
		layout.AddView(edit);
		return edit;
	}

	/// <summary>
	/// Wpisywanie jednej wartosci. Gdy save zwroci false, okno zostaje otwarte z informacja o bledzie.
	/// </summary>
	internal static void Edit(Context context, string title, string hint, string value, bool numeric, Func<string, bool> save, Action next)
	{
		LinearLayout layout = Column(context);
		EditText edit = new EditText(context);
		edit.InputType = InputTypes.ClassText | InputTypes.TextFlagCapSentences;
		if (numeric)
		{
			Numeric(edit, "auto");
		}
		edit.SetSingleLine(true);
		edit.ImeOptions = (next != null) ? Android.Views.InputMethods.ImeAction.Next : Android.Views.InputMethods.ImeAction.Done;
		edit.Text = value;
		edit.SetSelectAllOnFocus(true);
		layout.AddView(edit);
		if (hint != null)
		{
			TextView view = new TextView(context);
			view.Text = hint;
			layout.AddView(view);
		}
		AlertDialog.Builder builder = new AlertDialog.Builder(context);
		builder.SetTitle(title).SetView(layout).SetNegativeButton(CancelText, (EventHandler<DialogClickEventArgs>)null);
		builder.SetPositiveButton("OK", (EventHandler<DialogClickEventArgs>)null);
		if (next != null)
		{
			builder.SetNeutralButton(L.T("Dalej", "Next"), (EventHandler<DialogClickEventArgs>)null);
		}
		AlertDialog dialog = builder.Create();
		dialog.Window.SetSoftInputMode(SoftInput.StateAlwaysVisible);
		dialog.Show();
		bool Apply()
		{
			if (save(edit.Text))
			{
				dialog.Dismiss();
				return true;
			}
			edit.Error = L.T("Niepoprawna wartość", "Invalid value");
			return false;
		}
		dialog.GetButton((int)DialogButtonType.Positive).Click += delegate
		{
			Apply();
		};
		if (next != null)
		{
			dialog.GetButton((int)DialogButtonType.Neutral).Click += delegate
			{
				if (Apply())
				{
					next();
				}
			};
		}
		edit.EditorAction += (object s, TextView.EditorActionEventArgs e) =>
		{
			e.Handled = true;
			// Enter z klawiatury sprzetowej zglasza sie dwa razy (nacisniecie i puszczenie).
			if (dialog.IsShowing && (e.Event == null || e.Event.Action == KeyEventActions.Down) && Apply())
			{
				next?.Invoke();
			}
		};
		edit.RequestFocus();
	}

	/// <summary>
	/// Dane tury. trip == null: ustawienia dla nowych pomiarow; row >= 0: zmiana tylko od wiersza w dol.
	/// </summary>
	internal static void TripData(Context context, MainForm main, Trip trip, int row, bool writable, Action done)
	{
		bool current = trip == null;
		Trip source = trip ?? Trip.FromConfig();
		LinearLayout layout = Column(context);
		string dateText = source.Date.ToString("yyyy'.'MM'.'dd", System.Globalization.CultureInfo.InvariantCulture);
		EditText date = Field(layout, L.T("Data (RRRR.MM.DD)", "Date (YYYY.MM.DD)"), dateText, numeric: true);
		EditText decl = Field(layout, L.T("Deklinacja", "Declination"), source.AutoDecl ? "auto" : Trip.GetAng(source.DeclCorr), numeric: true);
		EditText comment = Field(layout, L.T("Komentarz", "Comment"), source.Comment, numeric: false);
		EditText next = current ? Field(layout, L.T("Następny numer startowy", "Next start ID"), Config.nextId.ToString(), numeric: true) : null;
		if (writable)
		{
			Button calendar = new Button(context);
			calendar.Text = L.T("Wybierz datę…", "Pick a date…");
			calendar.Click += delegate
			{
				if (!Trip.ParseDate(date.Text, out var day))
				{
					day = DateTime.Today;
				}
				new DatePickerDialog(context, (object s, DatePickerDialog.DateSetEventArgs e) =>
				{
					date.Text = e.Date.ToString("yyyy'.'MM'.'dd", System.Globalization.CultureInfo.InvariantCulture);
				}, day.Year, day.Month - 1, day.Day).Show();
			};
			layout.AddView(calendar);
			Button compute = new Button(context);
			compute.Text = L.T("Oblicz deklinację…", "Compute declination…");
			compute.Click += delegate
			{
				if (!Trip.ParseDate(date.Text, out var day))
				{
					day = DateTime.Today;
				}
				Declination(context, main.survey, day, delegate(double value)
				{
					decl.Text = Trip.GetAng(new Angle(value, 360));
				});
			};
			layout.AddView(compute);
		}
		ScrollView scroll = new ScrollView(context);
		scroll.AddView(layout);
		string title = current ? L.T("Bieżąca tura (nowe pomiary)", "Current trip (new shots)") : ((row >= 0) ? L.T("Tura od tego wiersza w dół", "Trip from this row down") : L.T("Tura tego pomiaru", "Trip of this shot"));
		AlertDialog dialog = new AlertDialog.Builder(context).SetTitle(title).SetView(scroll).SetPositiveButton("OK", (EventHandler<DialogClickEventArgs>)null).SetNegativeButton(CancelText, (EventHandler<DialogClickEventArgs>)null).Create();
		dialog.Show();
		Button ok = dialog.GetButton((int)DialogButtonType.Positive);
		if (!writable)
		{
			date.Enabled = decl.Enabled = comment.Enabled = false;
			ok.Enabled = false;
			return;
		}
		ok.Click += delegate
		{
			if (!Trip.ParseDate(date.Text, out var day))
			{
				date.Error = L.T("Niepoprawna data", "Invalid date");
				return;
			}
			if (date.Text == dateText)
			{
				day = source.Date;
			}
			Angle angle = source.DeclCorr;
			bool auto = decl.Text.Trim() == "auto";
			if (!auto && !Trip.SetAng(ref angle, decl.Text))
			{
				decl.Error = L.T("Niepoprawna liczba", "Invalid number");
				return;
			}
			if (current)
			{
				Config.tripDate = day;
				Config.declCorr = auto ? ((Angle)(-32768)) : angle;
				Config.tripComment = comment.Text;
				ID id = new ID(next.Text);
				if (id != ID.UNDEF)
				{
					Config.nextId = id;
				}
			}
			else if (row >= 0)
			{
				main.survey.SplitTrip(row, day, auto, angle, comment.Text);
			}
			else
			{
				main.survey.ChangeTrip(trip, day, auto, angle, comment.Text);
			}
			dialog.Dismiss();
			done();
		};
	}

	/// <summary>Wybor pliku do otwarcia albo miejsca i nazwy do zapisu (saveName != null).</summary>
	/// <summary>Miejsca na pasku wyboru pliku (naped, Pobrane, ostatni folder...): nazwa i sciezka.</summary>
	internal static Func<IList<(string Label, string Path)>> Places;

	/// <summary>Wywolywane po wejsciu do folderu (zapamietanie ostatniego).</summary>
	internal static Action<string> FolderOpened;

	internal static void Files(Context context, string folder, string extension, string saveName, IList<string> roots, Action<string> chosen)
	{
		LinearLayout layout = new LinearLayout(context);
		layout.Orientation = Orientation.Vertical;
		HorizontalScrollView bar = new HorizontalScrollView(context);
		LinearLayout row = new LinearLayout(context);
		row.Orientation = Orientation.Horizontal;
		row.SetPadding(Dp(context, 8), Dp(context, 4), Dp(context, 8), 0);
		bar.AddView(row);
		layout.AddView(bar);
		TextView path = new TextView(context);
		path.SetPadding(Dp(context, 16), Dp(context, 8), Dp(context, 16), Dp(context, 8));
		layout.AddView(path);
		ListView list = new ListView(context);
		layout.AddView(list, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(context, 320), 1f));
		EditText name = null;
		if (saveName != null)
		{
			name = new EditText(context);
			name.SetSingleLine(true);
			name.Text = saveName;
			layout.AddView(name);
		}
		AlertDialog.Builder builder = new AlertDialog.Builder(context).SetView(layout).SetTitle((saveName != null) ? L.T("Zapisz jako", "Save as") : L.T("Otwórz", "Open"));
		builder.SetNegativeButton(CancelText, (EventHandler<DialogClickEventArgs>)null);
		if (saveName != null)
		{
			builder.SetPositiveButton(L.T("Zapisz", "Save"), (EventHandler<DialogClickEventArgs>)null);
			builder.SetNeutralButton(L.T("Nowy folder", "New folder"), (EventHandler<DialogClickEventArgs>)null);
		}
		AlertDialog dialog = builder.Create();
		List<(string Text, string Path, bool Folder)> items = new List<(string, string, bool)>();
		bool Open(string dir)
		{
			string[] dirs;
			string[] files;
			try
			{
				dirs = Directory.GetDirectories(dir);
				files = Directory.GetFiles(dir);
			}
			catch
			{
				Toast.MakeText(context, L.T("Nie można otworzyć folderu", "Cannot open the folder"), ToastLength.Short).Show();
				return false;
			}
			folder = dir;
			path.Text = dir;
			FolderOpened?.Invoke(dir);
			items.Clear();
			if (!roots.Contains(dir) && Path.GetDirectoryName(dir) != null)
			{
				items.Add(("⬆  " + L.T("W górę", "Up") + " (" + Path.GetFileName(Path.GetDirectoryName(dir)) + ")", Path.GetDirectoryName(dir), true));
			}
			foreach (string d in dirs.Where(d => !Path.GetFileName(d).StartsWith(".")).OrderBy(d => d, StringComparer.CurrentCultureIgnoreCase))
			{
				items.Add(("📁  " + Path.GetFileName(d), d, true));
			}
			foreach (string f in files.Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase))
			{
				items.Add(("📄  " + Path.GetFileName(f), f, false));
			}
			list.Adapter = new ArrayAdapter<string>(context, Android.Resource.Layout.SimpleListItem1, items.Select(i => i.Text).ToArray());
			return true;
		}
		list.ItemClick += (object s, AdapterView.ItemClickEventArgs e) =>
		{
			(string Text, string Path, bool Folder) item = items[e.Position];
			if (item.Folder)
			{
				Open(item.Path);
			}
			else if (saveName != null)
			{
				name.Text = Path.GetFileName(item.Path);
			}
			else
			{
				dialog.Dismiss();
				chosen(item.Path);
			}
		};
		IList<(string Label, string Path)> places = Places?.Invoke() ?? roots.Select(r => (r, r)).ToList();
		foreach ((string Label, string Path) place in places)
		{
			Button button = new Button(context, null, Android.Resource.Attribute.ButtonStyleSmall);
			button.Text = place.Label;
			button.SetAllCaps(false);
			string target = place.Path;
			button.Click += delegate
			{
				Open(target);
			};
			row.AddView(button);
		}
		if (!Open(folder))
		{
			Open(roots[0]);
		}
		dialog.Show();
		if (saveName == null)
		{
			return;
		}
		dialog.GetButton((int)DialogButtonType.Positive).Click += delegate
		{
			string file = name.Text.Trim();
			if (file == "" || file.IndexOfAny(new char[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
			{
				name.Error = L.T("Niepoprawna nazwa", "Invalid name");
				return;
			}
			if (!file.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
			{
				file += extension;
			}
			string full = Path.Combine(folder, file);
			void Finish()
			{
				dialog.Dismiss();
				chosen(full);
			}
			if (File.Exists(full))
			{
				Ask(context, L.T("Plik już istnieje. Zastąpić?", "The file exists. Replace it?") + "\n" + file, L.T("Zastąp", "Replace"), Finish);
			}
			else
			{
				Finish();
			}
		};
		dialog.GetButton((int)DialogButtonType.Neutral).Click += delegate
		{
			Edit(context, L.T("Nowy folder", "New folder"), null, "", numeric: false, delegate(string s)
			{
				try
				{
					if (s.Trim() == "" || s.Contains('/'))
					{
						return false;
					}
					string dir = Path.Combine(folder, s.Trim());
					Directory.CreateDirectory(dir);
					return Open(dir);
				}
				catch
				{
					return false;
				}
			}, null);
		};
	}
}
