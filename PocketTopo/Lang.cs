using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PocketTopo;

/// <summary>
/// Teksty nowych funkcji w wielu jezykach. W kodzie sa po polsku i po angielsku, a pozostale
/// jezyki sa w slownikach Jezyki/jezyk-xx.txt (tekst angielski TAB tlumaczenie). Gdy tlumaczenia
/// brak, zostaje tekst angielski.
/// </summary>
internal static class Lang
{
	/// <summary>Jezyki do wyboru w opcjach (kod ISO 639-1 i nazwa we wlasnym jezyku).</summary>
	internal static readonly string[][] Languages = new string[11][]
	{
		new string[2] { "pl", "Polski" },
		new string[2] { "en", "English" },
		new string[2] { "de", "Deutsch" },
		new string[2] { "fr", "Français" },
		new string[2] { "es", "Español" },
		new string[2] { "pt", "Português" },
		new string[2] { "it", "Italiano" },
		new string[2] { "cs", "Čeština" },
		new string[2] { "sk", "Slovenčina" },
		new string[2] { "hu", "Magyar" },
		new string[2] { "sl", "Slovenščina" }
	};

	private static readonly object sync = new object();

	private static string loadedCode;

	private static Dictionary<string, string> dictionary;

	internal static string Code => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

	internal static string T(string pl, string en)
	{
		string code = Code;
		if (code == "pl")
		{
			return pl;
		}
		return Find(code, en);
	}

	/// <summary>Tlumaczenie tekstu angielskiego na jezyk o podanym kodzie.</summary>
	internal static string Find(string code, string en)
	{
		if (code == "en" || en == null)
		{
			return en;
		}
		lock (sync)
		{
			if (code != loadedCode)
			{
				loadedCode = code;
				dictionary = Load(code);
			}
			string text;
			return (dictionary != null && dictionary.TryGetValue(en, out text)) ? text : en;
		}
	}

	private static Dictionary<string, string> Load(string code)
	{
		try
		{
			using Stream stream = typeof(Lang).Assembly.GetManifestResourceStream("Jezyk." + code + ".txt");
			if (stream == null)
			{
				return null;
			}
			Dictionary<string, string> result = new Dictionary<string, string>();
			using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
			string line;
			while ((line = reader.ReadLine()) != null)
			{
				int tab = line.IndexOf('\t');
				if (tab <= 0 || line.StartsWith("#"))
				{
					continue;
				}
				result[Unescape(line.Substring(0, tab))] = Unescape(line.Substring(tab + 1));
			}
			return result;
		}
		catch
		{
			return null;
		}
	}

	private static string Unescape(string s)
	{
		if (s.IndexOf('\\') < 0)
		{
			return s;
		}
		StringBuilder sb = new StringBuilder(s.Length);
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			if (c == '\\' && i + 1 < s.Length)
			{
				i++;
				c = s[i] switch
				{
					'n' => '\n',
					't' => '\t',
					_ => s[i],
				};
			}
			sb.Append(c);
		}
		return sb.ToString();
	}
}
