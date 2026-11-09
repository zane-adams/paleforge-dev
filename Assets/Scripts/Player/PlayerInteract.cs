using UnityEngine;

public class PlayerInteract : MonoBehaviour
{
    private Camera cam;
    [SerializeField]
    private float distance = 3f;
    [SerializeField]
    private LayerMask mask;
    private PlayerUI playerUI;
    private InputManager inputManager;
    private readonly RaycastHit[] hits = new RaycastHit[16];

    // the layers the interact ray looks at
    public LayerMask Mask => mask;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        cam = GetComponent<PlayerLook>().cam;
        playerUI = GetComponent<PlayerUI>();
        inputManager = GetComponent<InputManager>();
    }

    // Update is called once per frame
    void Update()
    {
        playerUI.UpdateText(string.Empty);
        // create a ray at the center of the camera, shooting outwards
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        Debug.DrawRay(ray.origin, ray.direction * distance);
        // the nearest thing you can interact with along the ray (its collider can be on a child part of it)
        Interactable interactable = null;
        float best = float.MaxValue;
        int n = Physics.RaycastNonAlloc(ray, hits, distance, mask, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            if (hits[i].distance >= best) continue;
            Interactable it = hits[i].collider.GetComponentInParent<Interactable>();
            if (!it || !it.isActiveAndEnabled) continue;
            interactable = it;
            best = hits[i].distance;
        }
        if (interactable != null)
        {
            playerUI.UpdateText(interactable.promptMessage);
            if (inputManager.onFoot.Interact.triggered)
            {
                interactable.BaseInteract();
            }
        }
    }
}
