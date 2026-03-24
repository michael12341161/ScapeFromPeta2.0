using UnityEngine;

/// <summary>
/// Simple global keycard state for the current play session.
/// 
/// - Reset on each scene load / play session (static fields reset on domain reload).
/// - No Update() logic.
/// - Used by CollectKeyCard and FirstDoor.
/// </summary>
public class CardKey : MonoBehaviour
{
    public static bool HasKeycard { get; private set; }

    /// <summary>
    /// Marks that the player has collected the keycard.
    /// </summary>
    public static void GiveKeycard()
    {
        HasKeycard = true;
    }

    /// <summary>
    /// Optional manual reset if you ever need it (e.g. returning to main menu without domain reload).
    /// </summary>
    public static void ResetKeycard()
    {
        HasKeycard = false;
    }
}
