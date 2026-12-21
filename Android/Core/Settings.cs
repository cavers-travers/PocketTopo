// Replacement for the Windows registry: the same setting names, a different storage place.
using System.Collections.Generic;

namespace PocketTopo;

internal interface ISettingsStore
{
	string Load(string name);

	void Save(string name, string value);
}

internal class MemoryStore : ISettingsStore
{
	private readonly Dictionary<string, string> values = new Dictionary<string, string>();

	public string Load(string name)
	{
		return values.TryGetValue(name, out var value) ? value : null;
	}

	public void Save(string name, string value)
	{
		values[name] = value;
	}
}

internal class RegistryKey
{
	internal static ISettingsStore Store = new MemoryStore();

	internal RegistryKey OpenSubKey(string name, bool writable)
	{
		return this;
	}

	internal RegistryKey CreateSubKey(string name)
	{
		return this;
	}

	internal object GetValue(string name, object def)
	{
		return Store.Load(name) ?? def;
	}

	internal void SetValue(string name, object value)
	{
		Store.Save(name, (string)value);
	}

	internal void Close()
	{
	}
}

internal static class Registry
{
	internal static readonly RegistryKey CurrentUser = new RegistryKey();
}
