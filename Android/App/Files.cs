using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Widget;
using static PocketTopo.Dialogs;
using Path = System.IO.Path;

namespace PocketTopo;

/// <summary>Main menu, opening, saving, export and Android permissions.</summary>
public partial class MainActivity
{
	private const int RequestBluetooth = 1;

	private const int RequestStorage = 2;

	private const int RequestAllFiles = 3;

	private Action afterPermission;

	/// <summary>The user chose to work without file access; we do not ask again until the program is closed.</summary>
	private static bool ownFolder;

	private void MainMenu()
	{
		Menu(this, "PocketTopo",
			new Command(L.T("Otwórz…", "Open…"), () => IfSaved(() => WithStorage(OpenDialog))),
			new Command(L.T("Zapisz", "Save"), () => Save(null)),
			new Command(L.T("Zapisz jako…", "Save as…"), () => SaveAs(null)),
			new Command(L.T("Nowy plik w tym folderze", "New file in this folder"), () => IfSaved(main.NewFile), Config.actualFile != ""),
			new Command(L.T("Nowa jaskinia", "New cave"), () => IfSaved(main.NewCave)),
			new Command(L.T("Eksport…", "Export…"), ExportMenu),
			new Command(L.T("Import z VisualTopo…", "Import from VisualTopo…"), () => IfSaved(() => WithStorage(Import))),
			new Command(L.T("Bieżąca tura…", "Current trip…"), () => TripData(this, main, null, -1, true, RefreshAll)),
			new Command(L.T("Znaczniki i zdjęcia…", "Markers and photos…"), NotesList),
			new Command(L.T("Układ współrzędnych…", "Coordinate system…"), () => ChooseCrs(null)),
			new Command(L.T("Przyrząd pomiarowy…", "Instrument…"), DeviceMenu),
			new Command(L.T("Opcje…", "Options…"), Options),
			new Command(L.T("O programie", "About"), About));
	}

	/// <summary>Runs a command that will replace the data; asks about saving changes first.</summary>
	private void IfSaved(Action action)
	{
		if (!DataSet.Dirty)
		{
			action();
			RefreshAll();
			return;
		}
		new AlertDialog.Builder(this).SetMessage(L.T("Zapisać zmiany?", "Save changes?")).SetPositiveButton(L.T("Zapisz", "Save"), delegate
		{
			Save(action);
		}).SetNegativeButton(L.T("Nie zapisuj", "Don't save"), delegate
		{
			action();
			RefreshAll();
		}).SetNeutralButton(L.T("Anuluj", "Cancel"), (EventHandler<DialogClickEventArgs>)null).Show();
	}

	private void Save(Action then)
	{
		if (!Path.HasExtension(Config.actualFile))
		{
			SaveAs(then);
			return;
		}
		WithStorage(() => SaveTo(Config.actualFile, then));
	}

	private void SaveAs(Action then)
	{
		string name = (Config.actualFile == "") ? L.T("nowy", "new") : Path.GetFileNameWithoutExtension(Config.actualFile);
		WithStorage(() => Files(this, Folder(), ".top", name, Roots(), (string file) => SaveTo(file, then)));
	}

	private void SaveTo(string file, Action then)
	{
		try
		{
			main.SaveFile(file);
		}
		catch (Exception ex)
		{
			Message(this, L.T("Plik nie został zapisany!\n", "The file was not saved!\n") + file + "\n\n" + ex.Message);
			return;
		}
		Toast.MakeText(this, L.T("Zapisano", "Saved"), ToastLength.Short).Show();
		then?.Invoke();
		RefreshAll();
	}

	private void OpenDialog()
	{
		Files(this, Folder(), ".top", null, Roots(), delegate(string file)
		{
			if (!main.OpenFile(file))
			{
				Message(this, L.T("Nie można odczytać pliku:\n", "Cannot read the file:\n") + file);
			}
			Show(tab);
		});
	}

	private void Import()
	{
		Files(this, Folder(), ".tro", null, Roots(), delegate(string file)
		{
			System.Windows.Forms.FileDialog.Chosen = file;
			((System.Windows.Forms.MenuItem)main.menuImport.MenuItems[0]).PerformClick();
			Show(tab);
		});
	}

	private void ExportMenu()
	{
		Menu(this, L.T("Eksport", "Export"),
			new Command(L.T("Tekst (.txt)", "Text (.txt)"), () => Export(".txt", (string f) => Exporter.WriteText(f, main.survey))),
			new Command("Therion (.txt)", () => Export(".txt", (string f) => Therion.WriteExport(f, main.survey, main.outline, main.sideview))),
			new Command(L.T("DXF: plan i przekrój", "DXF: plan and side view"), ExportDxf),
			new Command(L.T("DXF: model 3D", "DXF: 3D model"), Export3D),
			new Command("Survex (.svx)", () => Export(".svx", (string f) => SurveyExport.WriteSurvex(f, main.survey))),
			new Command("Walls (.srv)", () => Export(".srv", (string f) => SurveyExport.WriteWalls(f, main.survey))),
			new Command("Google Earth (.kml)", ExportKml),
			new Command(L.T("Rysunek SVG: plan i przekrój", "SVG drawing: plan and side view"), ExportSvg),
			new Command("VisualTopo (.tro)", () => Export(".tro", delegate(string f)
			{
				System.Windows.Forms.FileDialog.Chosen = f;
				((System.Windows.Forms.MenuItem)main.menuExport.MenuItems[0]).PerformClick();
			})),
			new Command(L.T("Obraz tego widoku (.png)", "Image of this view (.png)"), () => Export(".png", delegate(string f)
			{
				using FileStream stream = File.Create(f);
				main.sketchView.plain = true;
				Bitmap bitmap = (tab >= Map3D) ? modelView.ToBitmap() : ((tab == Map) ? mapView : sketchView).ToBitmap();
				main.sketchView.plain = false;
				bitmap.Compress(Bitmap.CompressFormat.Png, 100, stream);
			}), tab >= Map));
	}

	private static string ExportName()
	{
		return (Config.actualFile == "") ? L.T("eksport", "export") : Path.GetFileNameWithoutExtension(Config.actualFile);
	}

	private void Export(string extension, Action<string> write)
	{
		WithStorage(() => Files(this, Folder(), extension, ExportName(), Roots(), delegate(string file)
		{
			Exported(file, write);
		}));
	}

	/// <summary>PC export functions do not report errors, so we check that the file really exists.</summary>
	private void Exported(string file, Action<string> write)
	{
		bool ok = false;
		try
		{
			string temp = Path.Combine(CacheDir.AbsolutePath, "eksport" + Path.GetExtension(file));
			File.Delete(temp);
			write(temp);
			if (File.Exists(temp) && new FileInfo(temp).Length > 0)
			{
				File.Copy(temp, file, true);
				File.Delete(temp);
				ok = true;
			}
		}
		catch (Exception ex)
		{
			Android.Util.Log.Error("PocketTopo", ex.ToString());
		}
		if (ok)
		{
			Toast.MakeText(this, L.T("Zapisano: ", "Saved: ") + Path.GetFileName(file), ToastLength.Short).Show();
		}
		else
		{
			Message(this, L.T("Eksport się nie udał:\n", "Export failed:\n") + file);
		}
	}

	private void Export3D()
	{
		bool[] on = new bool[1] { true };
		new AlertDialog.Builder(this).SetTitle(L.T("DXF: model 3D", "DXF: 3D model")).SetMultiChoiceItems(new string[1] { L.T("Uwzględnij deklinację", "Include declination") }, on, (object s, DialogMultiChoiceClickEventArgs e) =>
		{
			on[0] = e.IsChecked;
		}).SetNegativeButton(L.T("Anuluj", "Cancel"), (EventHandler<DialogClickEventArgs>)null).SetPositiveButton(L.T("Dalej", "Next"), delegate
		{
			Export(".dxf", (string f) => ThreeD.WriteDXF(f, main.survey, side: false, declination: on[0]));
		}).Show();
	}

	private void ExportDxf()
	{
		string[] names = new string[5] { L.T("Uwzględnij deklinację", "Include declination"), L.T("Numery punktów", "Station labels"), L.T("Siatka", "Grid"), L.T("Osobna warstwa na każdy kolor", "One layer per color"), L.T("Także inne pliki z folderu", "Also other files of the folder") };
		DXFWriter.Options[] flags = new DXFWriter.Options[5] { DXFWriter.Options.NONE, DXFWriter.Options.ENL, DXFWriter.Options.ENG, DXFWriter.Options.SEPC, DXFWriter.Options.ENA };
		bool[] on = new bool[5] { true, true, false, true, false };
		new AlertDialog.Builder(this).SetTitle("DXF").SetMultiChoiceItems(names, on, (object s, DialogMultiChoiceClickEventArgs e) =>
		{
			on[e.Which] = e.IsChecked;
		}).SetNegativeButton(L.T("Anuluj", "Cancel"), (EventHandler<DialogClickEventArgs>)null).SetPositiveButton(L.T("Dalej", "Next"), delegate
		{
			DXFWriter.Options o = DXFWriter.Options.ENS | DXFWriter.Options.SEPS | DXFWriter.Options.ENX | DXFWriter.Options.SEPX | DXFWriter.Options.SEPL | DXFWriter.Options.SEPG;
			for (int i = 0; i < flags.Length; i++)
			{
				o |= on[i] ? flags[i] : DXFWriter.Options.NONE;
			}
			if (!on[0])
			{
				o |= DXFWriter.Options.NODECL;
			}
			Edit(this, L.T("Skala 1:", "Scale 1:"), null, "500", true, delegate(string text)
			{
				if (!int.TryParse(text, out var scale) || scale < 1 || scale > 100000)
				{
					return false;
				}
				WithStorage(() => Files(this, Folder(), ".dxf", ExportName(), Roots(), delegate(string file)
				{
					string body = file.Substring(0, file.Length - 4);
					Exported(body + "_plan.dxf", (string f) => DXFWriter.WriteDXF(f, main.survey, main.outline, scale, o));
					Exported(body + L.T("_przekroj.dxf", "_side.dxf"), (string f) => DXFWriter.WriteDXF(f, main.survey, main.sideview, scale, o | DXFWriter.Options.SIDE));
				}));
				return true;
			}, null);
		}).Show();
	}

	private void WithBluetooth(Action action)
	{
		string[] needed = OperatingSystem.IsAndroidVersionAtLeast(31)
			? new string[] { Manifest.Permission.BluetoothScan, Manifest.Permission.BluetoothConnect }
			: new string[] { Manifest.Permission.AccessFineLocation };
		if (needed.All(p => CheckSelfPermission(p) == Permission.Granted))
		{
			action();
			return;
		}
		afterPermission = action;
		RequestPermissions(needed, RequestBluetooth);
	}

	private bool HasStorage()
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			return Android.OS.Environment.IsExternalStorageManager;
		}
		return CheckSelfPermission(Manifest.Permission.WriteExternalStorage) == Permission.Granted;
	}

	/// <summary>
	/// The program reads all .top files in the folder, so it needs access to folders, not to
	/// a single file. Without the permission it works only in its own folder.
	/// </summary>
	private void WithStorage(Action action)
	{
		if (HasStorage() || ownFolder)
		{
			action();
			return;
		}
		new AlertDialog.Builder(this).SetMessage(L.T("Aby czytać i zapisywać Twoje pliki .top, program potrzebuje zgody na dostęp do plików. Bez niej może używać tylko własnego folderu.", "To read and write your .top files the program needs access to files. Without it only its own folder can be used."))
			.SetPositiveButton(L.T("Udziel zgody", "Allow"), delegate
			{
				afterPermission = action;
				if (OperatingSystem.IsAndroidVersionAtLeast(30))
				{
					StartActivityForResult(new Intent(Android.Provider.Settings.ActionManageAppAllFilesAccessPermission, Android.Net.Uri.Parse("package:" + PackageName)), RequestAllFiles);
				}
				else
				{
					RequestPermissions(new string[] { Manifest.Permission.ReadExternalStorage, Manifest.Permission.WriteExternalStorage }, RequestStorage);
				}
			})
			.SetNegativeButton(L.T("Własny folder", "Own folder"), delegate
			{
				ownFolder = true;
				action();
			}).Show();
	}

	protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
	{
		base.OnActivityResult(requestCode, resultCode, data);
		if (requestCode == RequestAllFiles)
		{
			AfterPermission(run: true);
		}
		else
		{
			ExtraResult(requestCode, resultCode, data);
		}
	}

	public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
	{
		base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
		bool ok = grantResults.Length > 0 && grantResults.All(r => r == Permission.Granted);
		if (!ok && requestCode == RequestLocation)
		{
			Message(this, L.T("Bez zgody na lokalizację nie można odczytać GPS.", "Without the location permission the GPS cannot be read."));
		}
		if (!ok && requestCode == RequestBluetooth)
		{
			Message(this, L.T("Bez zgody na Bluetooth („Urządzenia w pobliżu”) nie można połączyć się z przyrządem.", "Without the Bluetooth (\"Nearby devices\") permission the instrument cannot be used."));
		}
		AfterPermission(ok || requestCode == RequestStorage);
	}

	private void AfterPermission(bool run)
	{
		Action action = afterPermission;
		afterPermission = null;
		if (run)
		{
			action?.Invoke();
		}
	}

	private List<string> Roots()
	{
		List<string> list = new List<string>();
		if (!HasStorage())
		{
			list.Add(GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir.AbsolutePath);
			return list;
		}
		list.Add(Android.OS.Environment.ExternalStorageDirectory.AbsolutePath);
		foreach (Java.IO.File dir in GetExternalFilesDirs(null))
		{
			// SD card: the program folder is <card>/Android/data/...
			int num = dir?.AbsolutePath.IndexOf("/Android/data/") ?? -1;
			if (num > 0 && !list.Contains(dir.AbsolutePath.Substring(0, num)))
			{
				list.Add(dir.AbsolutePath.Substring(0, num));
			}
		}
		foreach ((string _, string path) in Volumes())
		{
			// USB storage (OTG) and other drives visible with access to all files.
			if (!list.Contains(path))
			{
				list.Add(path);
			}
		}
		return list;
	}

	/// <summary>Mounted drives (Android 11+): system name and path.</summary>
	private List<(string Label, string Path)> Volumes()
	{
		List<(string, string)> list = new List<(string, string)>();
		if (!OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			return list;
		}
		try
		{
			Android.OS.Storage.StorageManager manager = (Android.OS.Storage.StorageManager)GetSystemService(StorageService);
			foreach (Android.OS.Storage.StorageVolume volume in manager.StorageVolumes)
			{
				string path = volume.Directory?.AbsolutePath;
				if (path != null && volume.State == Android.OS.Environment.MediaMounted && Directory.Exists(path))
				{
					list.Add((volume.GetDescription(this), path));
				}
			}
		}
		catch (Exception ex)
		{
			Android.Util.Log.Error("PocketTopo", ex.ToString());
		}
		return list;
	}

	/// <summary>Last opened folder in the file selection window.</summary>
	private string LastFolder
	{
		get
		{
			return GetSharedPreferences("PocketTopoFiles", FileCreationMode.Private).GetString("LastFolder", null);
		}
		set
		{
			ISharedPreferencesEditor editor = GetSharedPreferences("PocketTopoFiles", FileCreationMode.Private).Edit();
			editor.PutString("LastFolder", value);
			editor.Apply();
		}
	}

	/// <summary>Buttons at the top of the file selection window: drive, Downloads, Documents, PocketTopo folder, last folder.</summary>
	private List<(string Label, string Path)> Places()
	{
		List<(string, string)> list = new List<(string, string)>();
		List<string> roots = Roots();
		List<(string Label, string Path)> volumes = Volumes();
		for (int i = 0; i < roots.Count; i++)
		{
			string label = volumes.Where(v => v.Path == roots[i]).Select(v => v.Label).FirstOrDefault() ?? ((i == 0) ? L.T("Pamięć telefonu", "Phone storage") : L.T("Karta SD", "SD card"));
			list.Add(((i == 0) ? ("📱 " + label) : ("💾 " + label), roots[i]));
		}
		if (HasStorage())
		{
			foreach ((string label, string type) in new (string, string)[3]
			{
				(L.T("Pobrane", "Downloads"), Android.OS.Environment.DirectoryDownloads),
				(L.T("Dokumenty", "Documents"), Android.OS.Environment.DirectoryDocuments),
				("PocketTopo", null)
			})
			{
				string path = (type != null) ? Android.OS.Environment.GetExternalStoragePublicDirectory(type)?.AbsolutePath : Path.Combine(roots[0], "PocketTopo");
				if (path != null && Directory.Exists(path))
				{
					list.Add(("📂 " + label, path));
				}
			}
		}
		string last = LastFolder;
		if (last != null && Directory.Exists(last))
		{
			list.Insert(0, ("🕘 " + L.T("Ostatni", "Last"), last));
		}
		return list;
	}

	/// <summary>Folder where file selection starts: the last opened one, then the folder of the current file.</summary>
	private string Folder()
	{
		Dialogs.Places = Places;
		Dialogs.FolderOpened = delegate(string dir)
		{
			LastFolder = dir;
		};
		List<string> roots = Roots();
		string last = LastFolder;
		if (!string.IsNullOrEmpty(last) && Directory.Exists(last) && roots.Any(r => last.StartsWith(r)))
		{
			return last;
		}
		string dir = DataSet.ActualDirectory();
		if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) && roots.Any(r => dir.StartsWith(r)))
		{
			return dir;
		}
		if (HasStorage())
		{
			dir = Path.Combine(roots[0], "PocketTopo");
			try
			{
				Directory.CreateDirectory(dir);
				return dir;
			}
			catch
			{
			}
		}
		return roots[0];
	}
}
