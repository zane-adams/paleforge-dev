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
        // the Player prefab has no prompt text hooked up: without this check the error stopped
        // PlayerInteract every frame, so nothing could be interacted with
        if (promptText) promptText.text = promptMessage;
    }
}
