using UnityEngine;

public abstract class Interactable : MonoBehaviour
{
    // message shown to player when looking at an interactable
    public string promptMessage;

    // this will be called from player.
    public void BaseInteract()
    {
        Interact();
    }
    protected virtual void Interact()
    {
        // no code here, template function to be overridden by subclasses
    }

}
