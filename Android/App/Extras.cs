using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Locations;
using Android.OS;
using Android.Provider;
using Android.Widget;
using static PocketTopo.Dialogs;

namespace PocketTopo;

/// <summary>New commands: markers and photos, GPS, coordinate system, exports, line editing.</summary>
public partial class MainActivity
{
	private const int RequestLocation = 4;

	private const int RequestCamera = 5;

	private const int RequestGallery = 6;

	/// <summary>Ordinary camera app (when none accepts the "take a photo" request).</summary>
	private const int RequestCameraApp = 7;

	/// <summary>Time the camera was started [s since 1970]; newer gallery photos were taken meanwhile.</summary>
	private long cameraStart;

	/// <summary>Marker being edited (another app takes the photo, then the window opens again).</summary>
	private Station noteStation;

	private Note noteDraft;

	/// <summary>Marker at a leg: noteOriginal - being changed (null - new); false - station marker noteStation.</summary>
	private bool notePlaced;

	private Note noteOriginal;

	private Android.Net.Uri cameraUri;

	private void InitExtras()
	{
		SketchView.AskDeleteNote = delegate(Note note, Action yes)
		{
			Ask(this, L.T("Usunąć znacznik ", "Delete marker ") + note.Where + L.T("? Zdjęcia zostaną w folderze Pictures.", "? Photos stay in the Pictures folder."), L.T("Usuń", "Delete"), delegate
			{
				yes();
				RefreshAll();
			});
		};
		SketchView.AskText = delegate(string initial, Action<string> ok)
		{
			Edit(this, L.T("Napis na szkicu", "Sketch text"), L.T("Pusty tekst usuwa napis.", "Empty text removes it."), initial, numeric: false, delegate(string text)
			{
				ok(text);
				RefreshAll();
				return true;
			}, null);
		};
	}

	/// <summary>Program language; the window is recreated, the data stay.</summary>
	private void ChooseLanguage()
	{
		// Slovenian exists only in the windows of the PC version.
		string[][] list = Lang.Languages.Where((string[] l) => l[0] != "sl").ToArray();
		string[] codes = new string[1] { "" }.Concat(list.Select((string[] l) => l[0])).ToArray();
		string[] names = new string[1] { L.T("Jak w telefonie", "Phone default") }.Concat(list.Select((string[] l) => l[1])).ToArray();
		new AlertDialog.Builder(this).SetTitle(L.T("Język", "Language") + " / Language").SetSingleChoiceItems(names, Math.Max(0, Array.IndexOf(codes, Config.language)), (object s, DialogClickEventArgs e) =>
		{
			((AlertDialog)s).Dismiss();
			if (codes[e.Which] != Config.language)
			{
				Config.language = codes[e.Which];
				Recreate();
			}
		}).Show();
	}

	private void Tolerance()
	{
		Dialogs.Tolerance(this, RefreshAll);
	}

	private void NextWarning(int row)
	{
		int next = Checks.Next(main.database, row);
		if (next < 0)
		{
			Message(this, L.T("Nie ma niezgodnych pomiarów.", "No disagreeing shots."));
		}
		else
		{
			GoToTable((Station)main.database[next]);
		}
	}

	private void SplayMenu()
	{
		string[] names = new string[4]
		{
			L.T("Wszystkie", "All"),
			L.T("Tylko bieżącego punktu", "Current station only"),
			L.T("Ostatnie ", "Last ") + Survey.LastSplays,
			L.T("Ukryj", "Hide")
		};
		new AlertDialog.Builder(this).SetTitle(L.T("Domiary na szkicu", "Splays on the sketch")).SetSingleChoiceItems(names, Config.splayMode, (object s, DialogClickEventArgs e) =>
		{
			Config.splayMode = e.Which;
			((AlertDialog)s).Dismiss();
			RefreshAll();
		}).Show();
	}

	/// <summary>Menu with the "Edit" tool when a line is selected.</summary>
	private void EditLineMenu()
	{
		SketchView view = main.sketchView;
		Polygon line = view.Chosen;
		bool text = line is TextLabel;
		string[] colors = new string[7]
		{
			L.T("Czarny", "Black"),
			L.T("Szary", "Gray"),
			L.T("Brązowy", "Brown"),
			L.T("Niebieski", "Blue"),
			L.T("Czerwony", "Red"),
			L.T("Pomarańczowy", "Orange"),
			L.T("Zielony", "Green")
		};
		Menu(this, text ? L.T("Napis", "Text") : L.T("Kreska", "Line"),
			new Command(L.T("Kolor…", "Colour…"), () => Menu(this, L.T("Kolor", "Colour"), colors.Select((string name, int i) => new Command(name, delegate
			{
				view.SetChosenColor(Polygon.Pens[i]);
				RefreshAll();
			})).ToArray())),
			new Command(L.T("Zmień tekst…", "Change text…"), view.EditChosenText, text),
			new Command(L.T("Uprość (pętle i zawijasy)", "Simplify (loops and wiggles)"), delegate
			{
				if (!view.SimplifyChosen())
				{
					Toast.MakeText(this, L.T("Kreska jest już prosta.", "The line is already simple."), ToastLength.Short).Show();
				}
				RefreshAll();
			}, !text),
			new Command(L.T("Przesuń całą kreskę (przeciągnij)", "Move the whole line (drag)"), delegate
			{
				view.moveWhole = true;
				RefreshAll();
			}, !text),
			new Command(L.T("Połącz z inną kreską (dotknij jej)", "Join with another line (tap it)"), delegate
			{
				view.StartJoin();
				RefreshAll();
			}, !text),
			new Command(L.T("Usuń", "Delete"), delegate
			{
				view.DeleteChosen();
				RefreshAll();
			}),
			new Command(L.T("Odznacz", "Deselect"), delegate
			{
				view.ResetFocus();
				RefreshAll();
			}));
	}

	private static string NoteTitle(Note note)
	{
		return note.Where + "  " + Note.Name(note.kind) + ((note.text != "") ? (": " + note.text) : "") + ((note.photos.Count > 0) ? ("  (" + note.photos.Count + " " + L.T("zdj.", "ph.") + ")") : "");
	}

	private void NotesList()
	{
		List<Note> list = main.survey.notes.list;
		if (list.Count == 0)
		{
			Message(this, L.T("Brak znaczników. Dodaje się je w menu punktu (przytrzymaj punkt na mapie, szkicu albo wiersz tabeli) albo w menu planu i przekroju („Znacznik i zdjęcia tutaj”).", "No markers. Add them from the station menu (long-press a station or a table row) or from the plan and side view menu (\"Marker and photos here\")."));
			return;
		}
		Menu(this, L.T("Znaczniki i zdjęcia", "Markers and photos"), list.Select((Note note) => new Command(NoteTitle(note), delegate
		{
			Station s = main.survey.notes.Locate(note);
			if (s == null)
			{
				Message(this, L.T("Nie ma już punktu ", "Station not found: ") + note.Id);
				return;
			}
			Menu(this, NoteTitle(note),
				new Command(L.T("Znacznik i zdjęcia…", "Marker and photos…"), delegate
				{
					if (note.OnLeg)
					{
						EditPlacedNote(note, note.Copy());
					}
					else
					{
						EditNote(s);
					}
				}),
				new Command(L.T("Pokaż w danych", "Show in data"), () => GoToTable(s), s.idx >= 0),
				new Command(L.T("Pokaż na mapie", "Show on map"), () => GoTo(s, Map)),
				new Command(L.T("Pokaż na planie", "Show on plan"), () => GoTo(s, Plan)),
				new Command(L.T("Pokaż na przekroju", "Show on side view"), () => GoTo(s, Side)));
		})).ToArray());
	}

	private void EditNote(Station s)
	{
		if (s == null || s.num == ID.UNDEF || s.readOnly)
		{
			return;
		}
		noteStation = s;
		notePlaced = false;
		noteOriginal = null;
		noteDraft = main.survey.notes.For(s)?.Copy() ?? new Note
		{
			kind = Note.Info
		};
		ShowNote();
	}

	/// <summary>Marker at a leg: original - being changed (null - new), draft - its place and content.</summary>
	private void EditPlacedNote(Note original, Note draft)
	{
		if (draft == null)
		{
			Message(this, L.T("Nie ma ciągu, przy którym można postawić znacznik.", "There are no survey legs to put a marker on."));
			return;
		}
		Station s = main.survey.notes.Locate(draft);
		if (s == null)
		{
			return;
		}
		noteStation = s;
		notePlaced = true;
		noteOriginal = original;
		noteDraft = draft;
		ShowNote();
	}

	/// <summary>Station menu in the 3D view (long press).</summary>
	private void Station3DMenu(Station s)
	{
		bool own = !s.readOnly;
		Menu(this, s.num.ToString(),
			new Command(L.T("Znacznik i zdjęcia punktu…", "Marker and photos…"), () => EditNote(s), own),
			new Command(L.T("Pokaż w danych", "Show in data"), () => GoToTable(s), own && s.idx >= 0),
			new Command(L.T("Pokaż na mapie", "Show on map"), () => GoTo(s, Map)),
			new Command(L.T("Pokaż na planie", "Show on plan"), () => GoTo(s, Plan)),
			new Command(L.T("Pokaż na przekroju", "Show on side view"), () => GoTo(s, Side), own));
	}

	/// <summary>Menu of the selected pin ("Edit" tool).</summary>
	private void NoteMenu(Note note)
	{
		Menu(this, L.T("Znacznik ", "Marker ") + note.Where,
			new Command(L.T("Edytuj znacznik i zdjęcia…", "Edit marker and photos…"), () => EditPlacedNote(note, note.Copy())),
			new Command(L.T("Usuń znacznik", "Delete marker"), delegate
			{
				Ask(this, L.T("Usunąć znacznik? Zdjęcia zostaną w folderze Pictures.", "Delete the marker? Photos stay in the Pictures folder."), L.T("Usuń", "Delete"), delegate
				{
					main.survey.notes.Replace(note, null);
					RefreshAll();
				});
			}));
	}

	private void ShowNote()
	{
		LinearLayout layout = new LinearLayout(this);
		layout.Orientation = Orientation.Vertical;
		layout.SetPadding(Dialogs.Dp(this, 20), Dialogs.Dp(this, 8), Dialogs.Dp(this, 20), 0);
		Spinner kind = new Spinner(this);
		string[] names = Note.Order.Select(Note.Name).ToArray();
		ArrayAdapter<string> adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerItem, names);
		adapter.SetDropDownViewResource(Android.Resource.Layout.SimpleSpinnerDropDownItem);
		kind.Adapter = adapter;
		kind.SetSelection(Math.Max(0, Array.IndexOf(Note.Order, noteDraft.kind)));
		layout.AddView(kind);
		EditText text = new EditText(this);
		text.Hint = L.T("Opis (np. „ciasno, wieje”)", "Description");
		text.Text = noteDraft.text;
		text.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextFlagMultiLine | Android.Text.InputTypes.TextFlagCapSentences;
		layout.AddView(text);
		void Keep()
		{
			noteDraft.kind = Note.Order[Math.Max(0, kind.SelectedItemPosition)];
			noteDraft.text = text.Text.Trim();
		}
		AlertDialog dialog = null;
		foreach (string photo in noteDraft.photos.ToArray())
		{
			TextView view = new TextView(this);
			view.Text = "🖼 " + photo;
			view.SetPadding(0, Dialogs.Dp(this, 8), 0, Dialogs.Dp(this, 8));
			view.SetTextColor(new Color(21, 101, 192));
			view.Click += delegate
			{
				ShowPhoto(photo);
			};
			view.LongClick += delegate
			{
				Ask(this, L.T("Usunąć zdjęcie z listy? (plik zostaje w folderze Pictures)", "Remove the photo from the list? (the file stays in Pictures)"), L.T("Usuń", "Remove"), delegate
				{
					Keep();
					noteDraft.photos.Remove(photo);
					dialog?.Dismiss();
					ShowNote();
				});
			};
			layout.AddView(view);
		}
		Button camera = new Button(this);
		camera.Text = L.T("Zrób zdjęcie", "Take a photo");
		camera.Click += delegate
		{
			Keep();
			dialog?.Dismiss();
			TakePhoto();
		};
		layout.AddView(camera);
		Button gallery = new Button(this);
		gallery.Text = L.T("Zdjęcie z galerii", "Photo from gallery");
		gallery.Click += delegate
		{
			Keep();
			dialog?.Dismiss();
			if (PhotoFolderOrWarn() != null)
			{
				Intent intent = new Intent(Intent.ActionGetContent);
				intent.SetType("image/*");
				StartActivityForResult(Intent.CreateChooser(intent, L.T("Wybierz zdjęcie", "Choose a photo")), RequestGallery);
			}
		};
		layout.AddView(gallery);
		ScrollView scroll = new ScrollView(this);
		scroll.AddView(layout);
		dialog = new AlertDialog.Builder(this).SetTitle(notePlaced ? (L.T("Znacznik ", "Marker ") + noteDraft.Where) : (L.T("Punkt ", "Station ") + noteStation.num)).SetView(scroll).SetPositiveButton("OK", delegate
		{
			Keep();
			if (notePlaced)
			{
				main.survey.notes.Replace(noteOriginal, noteDraft);
			}
			else
			{
				main.survey.notes.Set(noteStation, noteDraft);
			}
			RefreshAll();
		}).SetNegativeButton(L.T("Anuluj", "Cancel"), (EventHandler<DialogClickEventArgs>)null).Create();
		dialog.Show();
	}

	private string PhotoFolderOrWarn()
	{
		string dir = Notes.PhotoFolder();
		if (dir == null)
		{
			Message(this, L.T("Najpierw zapisz plik - zdjęcia trafiają do folderu Pictures obok niego.", "Save the file first - photos go to the Pictures folder next to it."));
			return null;
		}
		return dir;
	}

	private void TakePhoto()
	{
		if (PhotoFolderOrWarn() == null)
		{
			return;
		}
		WithStorage(delegate
		{
			try
			{
				ContentValues values = new ContentValues();
				values.Put(MediaStore.MediaColumns.DisplayName, "PocketTopo_" + DateTime.Now.Ticks + ".jpg");
				values.Put(MediaStore.MediaColumns.MimeType, "image/jpeg");
				cameraUri = ContentResolver.Insert(MediaStore.Images.Media.ExternalContentUri, values);
				Intent intent = new Intent(MediaStore.ActionImageCapture);
				intent.PutExtra(MediaStore.ExtraOutput, cameraUri);
				intent.AddFlags(ActivityFlags.GrantWriteUriPermission | ActivityFlags.GrantReadUriPermission);
				try
				{
					StartActivityForResult(intent, RequestCamera);
					return;
				}
				catch (ActivityNotFoundException)
				{
				}
				// Android 11+: the "take a photo" request goes only to the system camera. Another camera
				// must be chosen explicitly.
				List<ResolveInfo> apps = PackageManager.QueryIntentActivities(intent, (PackageInfoFlags)0)?.ToList() ?? new List<ResolveInfo>();
				if (apps.Count == 1)
				{
					StartCamera(intent, apps[0]);
				}
				else if (apps.Count > 1)
				{
					Menu(this, L.T("Aparat", "Camera"), apps.Select((ResolveInfo app) => new Command(app.LoadLabel(PackageManager), () => StartCamera(intent, app))).ToArray());
				}
				else
				{
					DropCameraUri();
					StartCameraApp();
				}
			}
			catch (Exception ex)
			{
				DropCameraUri();
				Message(this, L.T("Nie można uruchomić aparatu:\n", "Cannot start the camera:\n") + ex.Message);
			}
		});
	}

	private void StartCamera(Intent intent, ResolveInfo app)
	{
		try
		{
			intent.SetClassName(app.ActivityInfo.PackageName, app.ActivityInfo.Name);
			StartActivityForResult(intent, RequestCamera);
		}
		catch (Exception ex)
		{
			DropCameraUri();
			Message(this, L.T("Nie można uruchomić aparatu:\n", "Cannot start the camera:\n") + ex.Message);
		}
	}

	/// <summary>
	/// Last resort: an ordinary camera app. After returning to the program the photos taken meanwhile
	/// are added to the marker.
	/// </summary>
	private void StartCameraApp()
	{
		try
		{
			cameraStart = Java.Lang.JavaSystem.CurrentTimeMillis() / 1000 - 2;
			StartActivityForResult(new Intent(MediaStore.IntentActionStillImageCamera), RequestCameraApp);
			Toast.MakeText(this, L.T("Zrób zdjęcie i wróć do PocketTopo.", "Take the photo and return to PocketTopo."), ToastLength.Long).Show();
		}
		catch (Exception ex)
		{
			Message(this, L.T("Nie można uruchomić aparatu. Zrób zdjęcie aparatem i dodaj je przyciskiem „Zdjęcie z galerii”.\n", "Cannot start the camera. Take the photo with the camera app and add it with \"Photo from gallery\".\n") + ex.Message);
		}
	}

	/// <summary>Removes the empty gallery entry prepared for the photo.</summary>
	private void DropCameraUri()
	{
		try
		{
			if (cameraUri != null)
			{
				ContentResolver.Delete(cameraUri, null, null);
			}
		}
		catch
		{
		}
		cameraUri = null;
	}

	/// <summary>Photos added to the gallery since cameraStart, oldest first.</summary>
	private List<Android.Net.Uri> NewPhotos()
	{
		List<Android.Net.Uri> list = new List<Android.Net.Uri>();
		try
		{
			string[] columns = new string[1] { IBaseColumns.Id };
			using Android.Database.ICursor cursor = ContentResolver.Query(MediaStore.Images.Media.ExternalContentUri, columns, MediaStore.MediaColumns.DateAdded + " >= ?", new string[1] { cameraStart.ToString() }, MediaStore.MediaColumns.DateAdded + " ASC");
			while (cursor != null && cursor.MoveToNext())
			{
				list.Add(ContentUris.WithAppendedId(MediaStore.Images.Media.ExternalContentUri, cursor.GetLong(0)));
			}
		}
		catch (Exception ex)
		{
			Android.Util.Log.Error("PocketTopo", ex.ToString());
		}
		return list;
	}

	/// <summary>Copies the photo to the Pictures folder next to the .top file.</summary>
	private bool CopyPhoto(Android.Net.Uri uri)
	{
		string dir = Notes.PhotoFolder();
		if (dir == null || uri == null || noteStation == null)
		{
			return false;
		}
		try
		{
			string type = ContentResolver.GetType(uri) ?? "";
			string name = Notes.NewPhotoName(noteStation, type.EndsWith("png") ? ".png" : ".jpg");
			Directory.CreateDirectory(dir);
			using Stream input = ContentResolver.OpenInputStream(uri);
			using FileStream output = File.Create(System.IO.Path.Combine(dir, name));
			input.CopyTo(output);
			output.Flush();
			if (output.Length == 0)
			{
				return false;
			}
			noteDraft.photos.Add(name);
			return true;
		}
		catch (Exception ex)
		{
			Android.Util.Log.Error("PocketTopo", ex.ToString());
			return false;
		}
	}

	private void ExtraResult(int requestCode, Result resultCode, Intent data)
	{
		if (requestCode == RequestCamera)
		{
			if (resultCode == Result.Ok && !CopyPhoto(cameraUri))
			{
				Message(this, L.T("Nie udało się zapisać zdjęcia.", "Could not save the photo."));
			}
			try
			{
				// The copy is in the Pictures folder; the gallery entry is no longer needed.
				if (cameraUri != null)
				{
					ContentResolver.Delete(cameraUri, null, null);
				}
			}
			catch
			{
			}
			cameraUri = null;
			if (noteStation != null)
			{
				ShowNote();
			}
		}
		else if (requestCode == RequestCameraApp)
		{
			// The camera does not return the photo: we take from the gallery those taken meanwhile.
			List<Android.Net.Uri> photos = NewPhotos();
			int copied = photos.Count((Android.Net.Uri uri) => CopyPhoto(uri));
			if (copied == 0)
			{
				Message(this, L.T("Nie znaleziono nowego zdjęcia. Możesz je dodać przyciskiem „Zdjęcie z galerii”.", "No new photo found. You can add it with \"Photo from gallery\"."));
			}
			if (noteStation != null)
			{
				ShowNote();
			}
		}
		else if (requestCode == RequestGallery)
		{
			if (resultCode == Result.Ok && data?.Data != null && !CopyPhoto(data.Data))
			{
				Message(this, L.T("Nie udało się skopiować zdjęcia.", "Could not copy the photo."));
			}
			if (noteStation != null)
			{
				ShowNote();
			}
		}
	}

	private void ShowPhoto(string name)
	{
		string dir = Notes.PhotoFolder();
		string path = (dir == null) ? null : System.IO.Path.Combine(dir, name);
		if (path == null || !File.Exists(path))
		{
			Message(this, L.T("Nie ma pliku: ", "File not found: ") + name);
			return;
		}
		BitmapFactory.Options options = new BitmapFactory.Options();
		options.InJustDecodeBounds = true;
		BitmapFactory.DecodeFile(path, options);
		int sample = 1;
		while (Math.Max(options.OutWidth, options.OutHeight) / sample > 2048)
		{
			sample *= 2;
		}
		options = new BitmapFactory.Options();
		options.InSampleSize = sample;
		Bitmap bitmap = BitmapFactory.DecodeFile(path, options);
		if (bitmap == null)
		{
			Message(this, L.T("Nie można odczytać zdjęcia.", "Cannot read the photo."));
			return;
		}
		try
		{
			int orientation = new Android.Media.ExifInterface(path).GetAttributeInt(Android.Media.ExifInterface.TagOrientation, 1);
			int degrees = orientation switch
			{
				6 => 90,
				3 => 180,
				8 => 270,
				_ => 0,
			};
			if (degrees != 0)
			{
				Android.Graphics.Matrix matrix = new Android.Graphics.Matrix();
				matrix.PostRotate(degrees);
				bitmap = Bitmap.CreateBitmap(bitmap, 0, 0, bitmap.Width, bitmap.Height, matrix, true);
			}
		}
		catch
		{
		}
		ImageView image = new ImageView(this);
		image.SetImageBitmap(bitmap);
		image.SetAdjustViewBounds(true);
		new AlertDialog.Builder(this).SetTitle(name).SetView(image).SetPositiveButton(L.T("Zamknij", "Close"), (EventHandler<DialogClickEventArgs>)null).Show();
	}

	/// <summary>Choice of the coordinate system; systems matching the position first.</summary>
	private void ChooseCrs(Action after, double lat = double.NaN, double lon = double.NaN)
	{
		if (double.IsNaN(lat) && !Crs.StartPosition(main.survey, out lat, out lon))
		{
			lat = (lon = double.NaN);
		}
		List<Crs> list = double.IsNaN(lat) ? new List<Crs>() : Crs.For(lat, lon);
		foreach (Crs c in Crs.All())
		{
			if (!list.Exists((Crs x) => x.epsg == c.epsg))
			{
				list.Add(c);
			}
		}
		string[] names = list.Select((Crs c) => c.name).ToArray();
		new AlertDialog.Builder(this).SetTitle(L.T("Układ współrzędnych punktów odniesienia", "Coordinate system of fixed points")).SetSingleChoiceItems(names, list.FindIndex((Crs c) => c.epsg == Config.crs), (object s, DialogClickEventArgs e) =>
		{
			Config.crs = list[e.Which].epsg;
			((AlertDialog)s).Dismiss();
			after?.Invoke();
		}).SetNegativeButton(L.T("Anuluj", "Cancel"), (EventHandler<DialogClickEventArgs>)null).Show();
	}

	private void ExportKml()
	{
		main.survey.Update();
		if (!Crs.IsReal(main.survey.refBase))
		{
			Message(this, L.T("Do eksportu KML potrzebny jest punkt odniesienia ze współrzędnymi (zakładka punktów odniesienia).", "KML export needs a fixed point with coordinates."));
			return;
		}
		Action export = () => Export(".kml", (string f) => SurveyExport.WriteKml(f, main.survey, main.outline));
		if (Crs.Current != null)
		{
			export();
			return;
		}
		Crs guess = Crs.Guess(main.survey.refBase.loc.e / 1000.0, main.survey.refBase.loc.n / 1000.0);
		if (guess != null)
		{
			Config.crs = guess.epsg;
		}
		ChooseCrs(export);
	}

	private void ExportSvg()
	{
		Edit(this, L.T("SVG: skala 1:", "SVG: scale 1:"), null, "500", numeric: true, delegate(string text)
		{
			if (!int.TryParse(text, out var scale) || scale < 1 || scale > 100000)
			{
				return false;
			}
			WithStorage(() => Files(this, Folder(), ".svg", ExportName(), Roots(), delegate(string file)
			{
				string body = file.Substring(0, file.Length - 4);
				Exported(body + "_plan.svg", (string f) => SvgWriter.Write(f, main.survey, main.outline, side: false, scale));
				Exported(body + L.T("_przekroj.svg", "_side.svg"), (string f) => SvgWriter.Write(f, main.survey, main.sideview, side: true, scale));
			}));
			return true;
		}, null);
	}

	/// <summary>GPS position (averaged) as coordinates of the reference point.</summary>
	private void GpsReference(int row)
	{
		afterPermission = () => StartGps(row);
		if (CheckSelfPermission(Manifest.Permission.AccessFineLocation) == Permission.Granted)
		{
			AfterPermission(run: true);
		}
		else
		{
			RequestPermissions(new string[2]
			{
				Manifest.Permission.AccessFineLocation,
				Manifest.Permission.AccessCoarseLocation
			}, RequestLocation);
		}
	}

	private class GpsListener : Java.Lang.Object, ILocationListener, IOnNmeaMessageListener
	{
		internal int count;

		internal double weight;

		internal double lat;

		internal double lon;

		internal double alt;

		internal double lastAccuracy;

		internal bool msl;

		/// <summary>Altitude above sea level from the last GGA sentence and its time.</summary>
		private double ggaAlt = double.NaN;

		private long ggaTime;

		internal Action Changed;

		public void OnLocationChanged(Android.Locations.Location location)
		{
			lastAccuracy = location.HasAccuracy ? location.Accuracy : 99.0;
			if (lastAccuracy > 50.0)
			{
				Changed?.Invoke();
				return;
			}
			double h = location.Altitude;
			bool sea = false;
			if (Build.VERSION.SdkInt >= BuildVersionCodes.UpsideDownCake && location.HasMslAltitude)
			{
				h = location.MslAltitudeMeters;
				sea = true;
			}
			else if (!double.IsNaN(ggaAlt) && SystemClock.ElapsedRealtime() - ggaTime < 5000)
			{
				h = ggaAlt;
				sea = true;
			}
			// More accurate shots count more.
			double w = 1.0 / Math.Max(1.0, lastAccuracy * lastAccuracy);
			lat += w * location.Latitude;
			lon += w * location.Longitude;
			alt += w * h;
			weight += w;
			msl = (count == 0) ? sea : (msl && sea);
			count++;
			Changed?.Invoke();
		}

		public void OnNmeaMessage(string message, long timestamp)
		{
			string[] f = message.Split(',');
			if (f.Length > 9 && f[0].Length >= 6 && f[0].Substring(3, 3) == "GGA" && f[6] != "0" && double.TryParse(f[9], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h))
			{
				ggaAlt = h;
				ggaTime = SystemClock.ElapsedRealtime();
			}
		}

		public void OnProviderDisabled(string provider)
		{
		}

		public void OnProviderEnabled(string provider)
		{
		}

		public void OnStatusChanged(string provider, Availability status, Bundle extras)
		{
		}
	}

	private void StartGps(int row)
	{
		LocationManager manager = (LocationManager)GetSystemService(LocationService);
		if (manager == null || !manager.IsProviderEnabled(LocationManager.GpsProvider))
		{
			Message(this, L.T("Włącz lokalizację (GPS) w telefonie.", "Turn on location (GPS) in the phone."));
			return;
		}
		GpsListener listener = new GpsListener();
		TextView text = new TextView(this);
		text.SetPadding(Dialogs.Dp(this, 20), Dialogs.Dp(this, 12), Dialogs.Dp(this, 20), 0);
		text.Text = L.T("Czekam na sygnał GPS (najlepiej pod gołym niebem)…", "Waiting for GPS (best under open sky)…");
		AlertDialog dialog = new AlertDialog.Builder(this).SetTitle(L.T("Współrzędne z GPS", "Coordinates from GPS")).SetView(text).SetPositiveButton(L.T("Zapisz", "Save"), (EventHandler<DialogClickEventArgs>)null).SetNegativeButton(L.T("Anuluj", "Cancel"), (EventHandler<DialogClickEventArgs>)null).Create();
		dialog.DismissEvent += delegate
		{
			manager.RemoveUpdates(listener);
			manager.RemoveNmeaListener(listener);
		};
		dialog.Show();
		Button save = dialog.GetButton((int)DialogButtonType.Positive);
		save.Enabled = false;
		listener.Changed = delegate
		{
			if (listener.count == 0)
			{
				text.Text = L.T("Za mała dokładność: ", "Accuracy too low: ") + listener.lastAccuracy.ToString("f0") + " m";
				return;
			}
			double lat = listener.lat / listener.weight;
			double lon = listener.lon / listener.weight;
			double alt = listener.alt / listener.weight;
			text.Text = L.T("Pomiarów: ", "Fixes: ") + listener.count + "\n" + L.T("Dokładność ostatniego: ", "Last accuracy: ") + listener.lastAccuracy.ToString("f0") + " m\n" + L.T("Szerokość: ", "Latitude: ") + lat.ToString("f6") + "°\n" + L.T("Długość: ", "Longitude: ") + lon.ToString("f6") + "°\n" + L.T("Wysokość: ", "Altitude: ") + alt.ToString("f0") + (listener.msl ? L.T(" m n.p.m.", " m a.s.l.") : L.T(" m nad elipsoidą (popraw ręcznie)", " m above ellipsoid (correct by hand)")) + "\n\n" + L.T("Odczekaj chwilę - wynik jest uśredniany.", "Wait a while - the result is averaged.");
			save.Enabled = true;
		};
		save.Click += delegate
		{
			double lat = listener.lat / listener.weight;
			double lon = listener.lon / listener.weight;
			double alt = listener.alt / listener.weight;
			dialog.Dismiss();
			Crs.SavePosition(lat, lon);
			Action store = delegate
			{
				Crs crs = Crs.Current;
				crs.FromGeo(lat, lon, out var e, out var n);
				main.survey.SetLocation(row, new MetricLocation((long)Math.Round(e * 1000.0), (long)Math.Round(n * 1000.0), (int)Math.Round(alt * 1000.0)));
				RefreshAll();
				Toast.MakeText(this, L.T("Zapisano w układzie ", "Saved in ") + crs.name, ToastLength.Long).Show();
			};
			if (Crs.Current == null)
			{
				ChooseCrs(store, lat, lon);
			}
			else
			{
				store();
			}
		};
		try
		{
			manager.RequestLocationUpdates(LocationManager.GpsProvider, 1000L, 0f, listener);
			manager.AddNmeaListener(listener, new Handler(Looper.MainLooper));
		}
		catch (Exception ex)
		{
			dialog.Dismiss();
			Message(this, ex.Message);
		}
	}
}

internal static partial class Dialogs
{
	internal static void Tolerance(Context context, Action done)
	{
		LinearLayout layout = Column(context);
		EditText dist = Field(layout, L.T("Odległość [cm]", "Distance [cm]"), (Config.tolDist / 10.0).ToString("0.#", Exporter.inv), numeric: true);
		EditText percent = Field(layout, L.T("lub % długości pomiaru (gdy więcej)", "or % of shot length (if more)"), (Config.tolPercent / 10.0).ToString("0.#", Exporter.inv), numeric: true);
		EditText angle = Field(layout, L.T("Kierunek [°]", "Direction [°]"), (Config.tolAngle / 10.0).ToString("0.0#", Exporter.inv), numeric: true);
		TextView example = new TextView(context);
		layout.AddView(example);
		void Example()
		{
			example.Text = (Crs.ParseGeo(dist.Text, 1000.0, out var d) && Crs.ParseGeo(percent.Text, 1000.0, out var p)) ? (L.T("Np. przy 2 m: ", "E.g. at 2 m: ") + Math.Max(d, 2.0 * p).ToString("0.#", Exporter.inv) + L.T(" cm, przy 50 m: ", " cm, at 50 m: ") + Math.Max(d, 50.0 * p).ToString("0.#", Exporter.inv) + " cm") : "";
		}
		dist.TextChanged += delegate
		{
			Example();
		};
		percent.TextChanged += delegate
		{
			Example();
		};
		Example();
		CheckBox warn = new CheckBox(context);
		warn.Text = L.T("Zaznaczaj niezgodne pomiary na czerwono", "Mark disagreeing shots red");
		warn.Checked = Config.warnings;
		layout.AddView(warn);
		TextView info = new TextView(context);
		info.Text = L.T("Pomiary tego samego ciągu (powtórzone lub wstecz) różniące się bardziej są oznaczane na czerwono. Te same granice decydują, które pomiary są łączone w ciąg.", "Repeated or backsight shots of one leg that differ more are marked red. The same limits decide which shots form a leg.");
		layout.AddView(info);
		AlertDialog dialog = new AlertDialog.Builder(context).SetTitle(L.T("Zgodność pomiarów", "Shot agreement")).SetView(layout).SetPositiveButton("OK", (EventHandler<DialogClickEventArgs>)null).SetNegativeButton(CancelText, (EventHandler<DialogClickEventArgs>)null).Create();
		dialog.Show();
		dialog.GetButton((int)DialogButtonType.Positive).Click += delegate
		{
			if (!Crs.ParseGeo(dist.Text, 100.0, out var d) || d < 0.5)
			{
				dist.Error = "0,5–100";
				return;
			}
			if (!Crs.ParseGeo(percent.Text, 10.0, out var p) || p < 0.0)
			{
				percent.Error = "0–10";
				return;
			}
			if (!Crs.ParseGeo(angle.Text, 20.0, out var a) || a < 0.2)
			{
				angle.Error = "0,2–20";
				return;
			}
			Config.tolPercent = (int)Math.Round(p * 10.0);
			Config.warnings = warn.Checked;
			Config.tolDist = (int)Math.Round(d * 10.0);
			Config.tolAngle = (int)Math.Round(a * 10.0);
			dialog.Dismiss();
			done();
		};
	}

	/// <summary>Declination from the IGRF model; ok receives degrees to enter in the trip.</summary>
	internal static void Declination(Context context, Survey survey, DateTime date, Action<double> ok)
	{
		bool known = Crs.StartPosition(survey, out var lat0, out var lon0);
		LinearLayout layout = Column(context);
		EditText lat = Field(layout, L.T("Szerokość geogr. [°, N dodatnia]", "Latitude [°, N positive]"), known ? lat0.ToString("0.#####", Exporter.inv) : "", numeric: true);
		EditText lon = Field(layout, L.T("Długość geogr. [°, E dodatnia]", "Longitude [°, E positive]"), known ? lon0.ToString("0.#####", Exporter.inv) : "", numeric: true);
		Crs crs = Crs.Current;
		CheckBox grid = new CheckBox(context);
		grid.Text = L.T("Azymuty względem siatki mapy (odejmij zbieżność południków)", "Azimuths to grid north (subtract convergence)");
		grid.Enabled = crs != null;
		layout.AddView(grid);
		TextView result = new TextView(context);
		result.SetPadding(0, Dp(context, 8), 0, Dp(context, 8));
		layout.AddView(result);
		TextView info = new TextView(context);
		info.Text = L.T("Model IGRF-14 (lata 1980–2029). Data: ", "IGRF-14 model (1980–2029). Date: ") + date.ToString("yyyy'.'MM'.'dd", Exporter.inv);
		layout.AddView(info);
		double value = double.NaN;
		void Compute()
		{
			value = double.NaN;
			if (!Crs.ParseGeo(lat.Text, 90.0, out var la) || !Crs.ParseGeo(lon.Text, 180.0, out var lo))
			{
				result.Text = L.T("Podaj położenie jaskini (wystarczy z dokładnością do kilku km).", "Enter the cave location (a few km is enough).");
				return;
			}
			if (!Geomag.Covers(date))
			{
				result.Text = L.T("Model obejmuje lata 1980–2029.", "The model covers 1980–2029.");
				return;
			}
			double d = Geomag.Declination(la, lo, 0.0, date);
			value = d;
			string text = L.T("Deklinacja: ", "Declination: ") + d.ToString("0.00", Exporter.inv) + "°";
			if (crs != null)
			{
				double g = crs.Convergence(la, lo);
				text += "\n" + L.T("Zbieżność (", "Convergence (") + crs.name + "): " + g.ToString("0.00", Exporter.inv) + "°";
				if (grid.Checked)
				{
					value = d - g;
					text += "\n" + L.T("Do wpisania: ", "To enter: ") + value.ToString("0.00", Exporter.inv) + "°";
				}
			}
			result.Text = text;
		}
		lat.TextChanged += delegate
		{
			Compute();
		};
		lon.TextChanged += delegate
		{
			Compute();
		};
		grid.CheckedChange += delegate
		{
			Compute();
		};
		Compute();
		ScrollView scroll = new ScrollView(context);
		scroll.AddView(layout);
		AlertDialog dialog = new AlertDialog.Builder(context).SetTitle(L.T("Obliczenie deklinacji", "Compute declination")).SetView(scroll).SetPositiveButton(L.T("Wpisz", "Use"), (EventHandler<DialogClickEventArgs>)null).SetNegativeButton(CancelText, (EventHandler<DialogClickEventArgs>)null).Create();
		dialog.Show();
		dialog.GetButton((int)DialogButtonType.Positive).Click += delegate
		{
			if (double.IsNaN(value))
			{
				return;
			}
			Crs.ParseGeo(lat.Text, 90.0, out var la);
			Crs.ParseGeo(lon.Text, 180.0, out var lo);
			Crs.SavePosition(la, lo);
			dialog.Dismiss();
			ok(value);
		};
	}
}
