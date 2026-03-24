using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Key data/identity.
/// Attach to a key GameObject and set keyId in the inspector.
/// </summary>
public class Key : MonoBehaviour
{
    [Tooltip("Unique id for this key. Doors can require a specific key id.")]
    public string keyId = "Key";

    [Tooltip("Reserved for compatibility with older setups.")]
    public bool persistToPlayerPrefs = false;

    private static readonly HashSet<string> CollectedKeyIds = new HashSet<string>();

    public static bool HasAnyKey()
    {
        return CollectedKeyIds.Count > 0;
    }

    public static bool HasKey(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        return CollectedKeyIds.Contains(id);
    }

    public static void GiveKey(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return;

        CollectedKeyIds.Add(id);
    }

    public static void ResetKeys()
    {
        CollectedKeyIds.Clear();
    }
}
