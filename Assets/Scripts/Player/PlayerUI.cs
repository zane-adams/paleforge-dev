using UnityEngine;
using TMPro;

public class PlayerUI : MonoBehaviour
{
    [SerializeField]
    private TextMeshProUGUI promptText;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }
    public void UpdateText(string promptMessage)
    {
        // nothing assigned in the Prompt Text slot (or it was deleted): skip instead of erroring every frame
        if (!promptText)
        {
            if (!warned)
            {
                warned = true;
                Debug.LogWarning("PlayerUI: 'Prompt Text' is empty. Drag your prompt TextMeshPro text into it on the Player.", this);
            }
            return;
        }
        promptText.text = promptMessage;
    }

    private bool warned;
}
