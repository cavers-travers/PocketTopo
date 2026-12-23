using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using static PocketTopo.Dialogs;
using Path = System.IO.Path;

namespace PocketTopo;

/// <summary>Program screen: layout, tabs and refresh. Commands are in Commands.cs and Files.cs.</summary>
[Activity(Label = "PocketTopo", MainLauncher = true, Exported = true, Theme = "@style/Wyglad", LaunchMode = LaunchMode.SingleTask, WindowSoftInputMode = SoftInput.AdjustResize, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard | ConfigChanges.UiMode)]
public partial class MainActivity : Activity
{
	private const int Data = 0;

	private const int Refs = 1;

	private const int Map = 2;

	private const int Plan = 3;

	private const int Side = 4;

	/// <summary>3D preview of the survey only.</summary>
	private const int Map3D = 5;

	/// <summary>3D preview of the survey with splays.</summary>
	private const int Splays3D = 6;

	/// <summary>The data live longer than the screen, because Android may recreate it.</summary>
	private static MainForm main;

	private static readonly Handler handler = new Handler(Looper.MainLooper);

	private static MainActivity actual;

	private static int tab;

	private TextView title;

	private TextView status;

	private Button undo;

	private Button redo;

	private LinearLayout tools;

	private View dataHeader;

	private View refsHeader;

	private ListView dataList;

	private ListView refsList;

	private TableAdapter dataTable;

	private TableAdapter refsTable;

	private DrawView mapView;

	private DrawView sketchView;

	private ModelView modelView;

	private readonly List<TextView> tabs = new List<TextView>();

	private readonly List<ToolButton> toolButtons = new List<ToolButton>();

	private bool refreshPosted;

	protected override void OnCreate(Bundle state)
	{
		base.OnCreate(state);
		actual = this;
		if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
		{
			// Android 13+: "back" through the dispatcher (predictive back), older versions - OnBackPressed.
			OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackCallback(this));
		}
		bool first = main == null;
		string crash = null;
		if (first)
		{
			string file = Path.Combine(FilesDir.AbsolutePath, "awaria.txt");
			if (File.Exists(file))
			{
				crash = File.ReadAllText(file);
				File.Delete(file);
			}
			Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += delegate(object sender, Android.Runtime.RaiseThrowableEventArgs e)
			{
				File.WriteAllText(file, DateTime.Now + "\nAndroid " + Build.VERSION.Release + ", " + Build.Model + "\n" + e.Exception);
			};
			RegistryKey.Store = new PrefsStore(Application.Context);
			// Emergency backups (~back1.top, ~back2.top) are in the private program folder.
			Directory.SetCurrentDirectory(FilesDir.AbsolutePath);
			SerialPort.Connector = (string name) => new DistoLink(name);
			SketchView.Delay = (Action action, int ms) => handler.PostDelayed(action, ms);
			Config.ApplyLanguage();
			main = new MainForm();
			Cavway.DataReady += delegate
			{
				handler.Post(main.StoreCavway);
			};
			handler.PostDelayed(Tick, 1000);
		}
		BuildScreen();
		main.StateChanged += Main_StateChanged;
		main.LastSelected += Main_LastSelected;
		if (first)
		{
			try
			{
				main.LoadLast();
			}
			catch (Exception ex)
			{
				Message(this, L.T("Nie udało się wczytać ostatniego pliku: ", "Cannot load the last file: ") + ex.Message);
			}
			if (Path.HasExtension(Config.actualFile) && !File.Exists(Config.actualFile))
			{
				Toast.MakeText(this, L.T("Nie ma dostępu do pliku: ", "Cannot access the file: ") + Config.actualFile, ToastLength.Long).Show();
			}
		}
		Show(tab);
		SelectTool(toolButtons[0]);
		if (crash != null)
		{
			Message(this, L.T("Ostatnio program zamknął się z powodu błędu. Zrób zrzut tego okna:\n\n", "The program crashed last time. Please take a screenshot:\n\n") + crash);
		}
	}

	protected override void OnDestroy()
	{
		main.StateChanged -= Main_StateChanged;
		main.LastSelected -= Main_LastSelected;
		if (actual == this)
		{
			actual = null;
		}
		base.OnDestroy();
	}

	protected override void OnResume()
	{
		base.OnResume();
		Link.appActive = true;
		if (Config.autoConnect && !Link.IsOpen())
		{
			Link.Open();
		}
	}

	protected override void OnPause()
	{
		base.OnPause();
		Link.appActive = false;
		if (Cavway.state == Cavway.State.Searching)
		{
			Link.Close();
		}
		try
		{
			main.dataSet.BackupNow();
		}
		catch (Exception ex)
		{
			Android.Util.Log.Error("PocketTopo", ex.ToString());
		}
	}

#pragma warning disable CS0672, CS0618
	public override void OnBackPressed()
	{
		Back();
	}

	/// <summary>Time of the last "back" with nothing to undo: a second such press hides the program.</summary>
	private long lastBack;

	/// <summary>The system back button undoes the last change; when there is nothing to undo, two presses hide the program.</summary>
	private void Back()
	{
		Drawing list = ActualList;
		bool can = (list != null) ? list.CanUndo() : main.survey.undo.CanUndo();
		if (can)
		{
			UndoRedo(again: false);
			lastBack = 0L;
			return;
		}
		long now = Android.OS.SystemClock.UptimeMillis();
		if (now - lastBack < 2500)
		{
			MoveTaskToBack(true);
			return;
		}
		lastBack = now;
		Toast.MakeText(this, L.T("Nie ma czego cofnąć. Naciśnij jeszcze raz, aby ukryć program.", "Nothing to undo. Press again to hide the app."), ToastLength.Short).Show();
	}

	private class BackCallback : Java.Lang.Object, Android.Window.IOnBackInvokedCallback
	{
		private readonly MainActivity activity;

		internal BackCallback(MainActivity activity)
		{
			this.activity = activity;
		}

		public void OnBackInvoked()
		{
			activity.Back();
		}
	}
#pragma warning restore CS0672, CS0618

	private static void Tick()
	{
		handler.PostDelayed(Tick, 1000);
		try
		{
			main.Tick();
		}
		catch (Exception ex)
		{
			Android.Util.Log.Error("PocketTopo", ex.ToString());
		}
		actual?.ShowStatus();
	}

	private int Dp(float v)
	{
		return Dialogs.Dp(this, v);
	}

	private void BuildScreen()
	{
		LinearLayout root = new LinearLayout(this);
		root.Orientation = Orientation.Vertical;
		root.SetBackgroundColor(new Color(38, 50, 56));

		LinearLayout bar = new LinearLayout(this);
		LinearLayout titles = new LinearLayout(this);
		titles.Orientation = Orientation.Vertical;
		titles.SetGravity(GravityFlags.CenterVertical);
		titles.SetPadding(Dp(12), 0, 0, 0);
		title = new TextView(this);
		title.SetTextColor(Color.White);
		title.SetTextSize(Android.Util.ComplexUnitType.Sp, 16f);
		title.SetSingleLine(true);
		title.Ellipsize = TextUtils.TruncateAt.Middle;
		status = new TextView(this);
		status.SetTextColor(new Color(176, 190, 197));
		status.SetTextSize(Android.Util.ComplexUnitType.Sp, 12f);
		status.SetSingleLine(true);
		titles.AddView(title);
		titles.AddView(status);
		titles.Click += delegate
		{
			DeviceMenu();
		};
		bar.AddView(titles, new LinearLayout.LayoutParams(0, Dp(52), 1f));
		undo = BarButton(bar, "↶", L.T("Cofnij", "Undo"), delegate
		{
			UndoRedo(again: false);
		});
		redo = BarButton(bar, "↷", L.T("Ponów", "Redo"), delegate
		{
			UndoRedo(again: true);
		});
		BarButton(bar, "⋮", "Menu", MainMenu);
		root.AddView(bar);

		tools = new LinearLayout(this);
		tools.SetBackgroundColor(new Color(236, 239, 241));
		AddTool(ToolButton.Kind.Move, null, L.T("Przesuwanie", "Move"));
		AddTool(ToolButton.Kind.Pen, MainForm.black, L.T("Czarny", "Black"));
		AddTool(ToolButton.Kind.Pen, MainForm.gray, L.T("Szary", "Gray"));
		AddTool(ToolButton.Kind.Pen, MainForm.brown, L.T("Brązowy", "Brown"));
		AddTool(ToolButton.Kind.Pen, MainForm.blue, L.T("Niebieski", "Blue"));
		AddTool(ToolButton.Kind.Pen, MainForm.red, L.T("Czerwony", "Red"));
		AddTool(ToolButton.Kind.Pen, MainForm.orange, L.T("Pomarańczowy", "Orange"));
		AddTool(ToolButton.Kind.Pen, MainForm.green, L.T("Zielony", "Green"));
		AddTool(ToolButton.Kind.Erase, null, L.T("Gumka", "Eraser"));
		AddTool(ToolButton.Kind.Pin, null, L.T("Przypnij kreskę", "Pin a line"));
		AddTool(ToolButton.Kind.Text, null, L.T("Napis", "Text"));
		AddTool(ToolButton.Kind.Edit, null, L.T("Popraw kreskę", "Edit a line"));
		root.AddView(tools);

		dataTable = new TableAdapter(this, main.database, new TableColumn[]
		{
			new TableColumn(0, L.T("Od", "From"), 46f),
			new TableColumn(1, L.T("Do", "To"), 46f),
			new TableColumn(2, L.T("Dług.", "Dist"), 56f),
			new TableColumn(3, L.T("Azym.", "Azim."), 50f),
			new TableColumn(4, L.T("Nach.", "Incl."), 48f),
			new TableColumn(Station.DeclCol, L.T("Dekl.", "Decl."), 44f),
			new TableColumn(Station.DateCol, L.T("Data", "Date"), 72f)
		}, shots: true);
		dataTable.IsSelected = (int row) => row == main.survey.selectedRow;
		dataTable.rows = new TableRows { mode = (TableRows.Mode)GetSharedPreferences("PocketTopoTable", FileCreationMode.Private).GetInt("Mode", 0) };
		dataTable.Clicked = DataClick;
		dataTable.LongClicked = DataMenu;
		refsTable = new TableAdapter(this, main.references, new TableColumn[]
		{
			new TableColumn(0, L.T("Punkt", "Station"), 50f),
			new TableColumn(1, L.T("Wschód", "East"), 80f),
			new TableColumn(2, L.T("Północ", "North"), 80f),
			new TableColumn(3, L.T("Wysokość", "Altitude"), 60f)
		}, shots: false);
		refsTable.Clicked = delegate(int row, int col)
		{
			EditCell(main.references, row, col);
		};
		refsTable.LongClicked = RefsMenu;
		dataHeader = dataTable.Header();
		refsHeader = refsTable.Header();
		root.AddView(dataHeader);
		root.AddView(refsHeader);

		FrameLayout content = new FrameLayout(this);
		content.SetBackgroundColor(Color.White);
		dataList = Table(content, dataTable, L.T("Dodaj wiersz", "Add row"), delegate
		{
			main.InsertRow(-1);
		});
		refsList = Table(content, refsTable, L.T("Dodaj punkt", "Add station"), delegate
		{
			main.InsertReference(-1);
		});
		mapView = new DrawView(this, main.mapView, main.mapView.PaintDirect);
		mapView.CurrentMap = () => main.mapMap;
		mapView.LongPressed = MapMenu;
		content.AddView(mapView);
		sketchView = new DrawView(this, main.sketchView, delegate(AndroidGraphics g)
		{
			main.sketchView.PaintDirect(g);
		});
		sketchView.CurrentMap = () => (tab == Side) ? main.sideviewMap : main.outlineMap;
		sketchView.Editing = () => main.sketchView.erase || main.sketchView.pinTool || main.sketchView.pen != null || XSection.actual != null;
		sketchView.LongPressed = SketchMenu;
		sketchView.PenTool = () => sketchView.Editing() || main.sketchView.textTool || main.sketchView.editTool;
		sketchView.RotationSlot = () => (tab == Side) ? 1 : 0;
		InitExtras();
		content.AddView(sketchView);
		modelView = new ModelView(this, main.view3D);
		content.AddView(modelView);
		modelView.AttachHeightBox(content);
		modelView.LongPressed = Station3DMenu;
		root.AddView(content, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));

		LinearLayout bottom = new LinearLayout(this);
		string[] names = new string[7] { L.T("Dane", "Data"), L.T("Punkty", "Refs"), L.T("Mapa", "Map"), L.T("Plan", "Plan"), L.T("Przekrój", "Side"), L.T("Ciąg\n3D", "Legs\n3D"), L.T("Domiary\n3D", "Splays\n3D") };
		for (int i = 0; i < names.Length; i++)
		{
			int num = i;
			TextView view = new TextView(this);
			view.Text = names[i];
			view.Gravity = GravityFlags.Center;
			// Seven tabs must fit on a narrow screen.
			view.SetTextSize(Android.Util.ComplexUnitType.Sp, 11f);
			view.SetMaxLines(2);
			view.Click += delegate
			{
				Show(num);
			};
			tabs.Add(view);
			bottom.AddView(view, new LinearLayout.LayoutParams(0, Dp(48), 1f));
		}
		root.AddView(bottom);
		SetContentView(root);
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			// New Android versions draw the program also under the system bars.
			Window.SetDecorFitsSystemWindows(false);
			root.SetOnApplyWindowInsetsListener(new InsetsListener());
		}
	}

	private class InsetsListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
	{
		public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				Insets i = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
				v.SetPadding(i.Left, i.Top, i.Right, i.Bottom);
				return WindowInsets.Consumed;
			}
			return insets;
		}
	}

	private Button BarButton(LinearLayout bar, string text, string description, Action click)
	{
		Button button = new Button(this);
		button.Text = text;
		button.ContentDescription = description;
		button.SetTextSize(Android.Util.ComplexUnitType.Sp, 22f);
		button.SetTextColor(Color.White);
		button.SetBackgroundColor(Color.Transparent);
		button.SetPadding(0, 0, 0, 0);
		button.Click += delegate
		{
			click();
		};
		bar.AddView(button, new LinearLayout.LayoutParams(Dp(48), Dp(52)));
		return button;
	}

	private void AddTool(ToolButton.Kind kind, System.Drawing.Pen pen, string description)
	{
		ToolButton button = new ToolButton(this, kind, pen);
		button.ContentDescription = description;
		button.Click += delegate
		{
			SelectTool(button);
		};
		toolButtons.Add(button);
		tools.AddView(button, new LinearLayout.LayoutParams(0, Dp(44), 1f));
	}

	private ListView Table(FrameLayout content, TableAdapter adapter, string add, Action click)
	{
		ListView list = new ListView(this);
		Button button = new Button(this);
		button.Text = "+  " + add;
		button.Click += delegate
		{
			click();
		};
		list.AddFooterView(button);
		list.Adapter = adapter;
		content.AddView(list);
		return list;
	}

	private void SelectTool(ToolButton button)
	{
		foreach (ToolButton b in toolButtons)
		{
			b.Selected = b == button;
			b.Invalidate();
		}
		XSection.actual = null;
		main.sketchView.pen = button.Pen;
		main.sketchView.erase = button.Tool == ToolButton.Kind.Erase;
		main.sketchView.offset = false;
		bool pin = button.Tool == ToolButton.Kind.Pin;
		if (pin && !main.sketchView.pinTool)
		{
			Toast.MakeText(this, L.T("Dotknij kreski lub znacznika, a potem odcinka ciągu", "Tap a line or a marker, then a survey leg"), ToastLength.Long).Show();
		}
		main.sketchView.pinTool = pin;
		bool text = button.Tool == ToolButton.Kind.Text;
		bool edit = button.Tool == ToolButton.Kind.Edit;
		if (text && !main.sketchView.textTool)
		{
			Toast.MakeText(this, L.T("Dotknij miejsca na napis albo istniejącego napisu", "Tap where the text goes or an existing text"), ToastLength.Long).Show();
		}
		if (edit && !main.sketchView.editTool)
		{
			Toast.MakeText(this, L.T("Dotknij kreski, aby ją wybrać; przeciągnij ją, aby wygiąć; przytrzymaj - kolor, łączenie", "Tap a line to select it; drag it to bend; long-press - colour, join"), ToastLength.Long).Show();
		}
		main.sketchView.textTool = text;
		main.sketchView.editTool = edit;
		main.sketchView.ResetFocus();
	}

	private void Show(int num)
	{
		tab = num;
		bool sketch = num == Plan || num == Side;
		bool model = num == Map3D || num == Splays3D;
		dataList.Visibility = dataHeader.Visibility = (num == Data) ? ViewStates.Visible : ViewStates.Gone;
		refsList.Visibility = refsHeader.Visibility = (num == Refs) ? ViewStates.Visible : ViewStates.Gone;
		mapView.Visibility = (num == Map) ? ViewStates.Visible : ViewStates.Gone;
		sketchView.Visibility = tools.Visibility = sketch ? ViewStates.Visible : ViewStates.Gone;
		modelView.Visibility = model ? ViewStates.Visible : ViewStates.Gone;
		if (!model)
		{
			main.view3D.EndGridEdit();
		}
		for (int i = 0; i < tabs.Count; i++)
		{
			tabs[i].SetTextColor((i == num) ? Color.White : new Color(144, 164, 174));
			tabs[i].SetBackgroundColor((i == num) ? new Color(69, 90, 100) : Color.Transparent);
		}
		if (num == Map)
		{
			main.mapView.Setup();
		}
		else if (num == Plan)
		{
			main.sketchView.Setup(main.outline, main.outlineMap, side: false);
		}
		else if (num == Side)
		{
			main.sketchView.Setup(main.sideview, main.sideviewMap, side: true);
		}
		else if (model)
		{
			main.view3D.Setup(splays: num == Splays3D);
		}
		RefreshAll();
	}

	private Drawing ActualList => (tab == Plan) ? main.outline : ((tab == Side) ? main.sideview : null);

	private void RefreshAll()
	{
		refreshPosted = false;
		dataTable.Refresh();
		refsTable.NotifyDataSetChanged();
		main.Refresh();
		Drawing list = ActualList;
		undo.Enabled = (list != null) ? list.CanUndo() : (tab < Map && main.survey.undo.CanUndo());
		redo.Enabled = (list != null) ? list.CanRedo() : (tab < Map && main.survey.undo.CanRedo());
		undo.Alpha = undo.Enabled ? 1f : 0.35f;
		redo.Alpha = redo.Enabled ? 1f : 0.35f;
		ShowStatus();
	}

	private void ShowStatus()
	{
		string name = (Config.actualFile == "") ? L.T("(nowy plik)", "(new file)") : Path.GetFileNameWithoutExtension(Config.actualFile);
		title.Text = name + (DataSet.Dirty ? " *" : "");
		string text;
		if (Config.portName == "")
		{
			text = L.T("bez przyrządu", "no instrument");
		}
		else if (Cavway.Selected)
		{
			text = Cavway.state switch
			{
				Cavway.State.Searching => L.T("szukam Cavway…", "searching for Cavway…"),
				Cavway.State.Connecting => L.T("łączę z ", "connecting to ") + Cavway.deviceName,
				Cavway.State.Connected => "● " + Cavway.deviceName,
				Cavway.State.NotFound => L.T("nie znaleziono Cavway", "Cavway not found"),
				Cavway.State.Lost => L.T("rozłączony: ", "disconnected: ") + Cavway.deviceName,
				Cavway.State.Failed => L.T("błąd połączenia: ", "connection failed: ") + Cavway.deviceName,
				Cavway.State.NoBluetooth => L.T("Cavway: Bluetooth wyłączony", "Cavway: Bluetooth is off"),
				Cavway.State.Denied => L.T("odmowa dostępu (parowanie?)", "access denied (pairing?)"),
				_ => L.T("Cavway niepołączony", "Cavway not connected")
			};
		}
		else
		{
			string device = Config.portName.Split(' ')[0];
			text = Link.IsConnected() ? ("● " + device) : (Link.IsOpen() ? (L.T("łączę z ", "connecting to ") + device) : (device + L.T(": niepołączony", ": not connected")));
		}
		status.Text = text;
	}

	private void Main_StateChanged(object sender, EventArgs e)
	{
		// Many changes at once (e.g. loading a file) refresh the screen only once.
		if (!refreshPosted)
		{
			refreshPosted = true;
			handler.Post(RefreshAll);
		}
	}

	private void Main_LastSelected(object sender, EventArgs e)
	{
		RefreshAll();
		handler.Post(delegate
		{
			dataList.SetSelection(dataTable.Count);
			refsList.SetSelection(refsTable.Count);
		});
	}

	private void UndoRedo(bool again)
	{
		Drawing list = ActualList;
		if (list != null)
		{
			if (again)
			{
				list.Redo(main.sketchView);
			}
			else
			{
				list.Undo(main.sketchView);
			}
		}
		else if (again)
		{
			main.survey.undo.DoRedo();
		}
		else
		{
			main.survey.undo.DoUndo();
		}
		RefreshAll();
	}
}
