using UnityEngine;

public class HeldItemController : MonoBehaviour
{
    [Header("Références")]
    public HotbarController hotbar;
    public InventoryContainer playerInventory;
    public Transform handPoint; // Un GameObject vide enfant de la caméra (ou de la main)
    
    [Header("Visée")]
    [SerializeField] private Camera mainCamera;
    [SerializeField] private float aimDistance = 20f;
    [SerializeField] private float minAimDistance = 2f;
    [SerializeField] private LayerMask aimLayerMask = ~0;

    private GameObject _currentModel;
    private ItemData _currentItem;
    private bool _isUsingItem;

    private void OnEnable()
    {
        if (playerInventory != null)
            playerInventory.OnInventoryChanged += RefreshHeldItem;
    }

    private void OnDisable()
    {
        if (playerInventory != null)
            playerInventory.OnInventoryChanged -= RefreshHeldItem;
    }

    private void Start()
    {
        RefreshHeldItem();
    }
    
    private void LateUpdate()
    {
        if (_currentModel == null || _currentItem == null || !_currentItem.aimAtCenterScreen)
            return;

        if (mainCamera == null)
            mainCamera = Camera.main;
        if (mainCamera == null) return;

        // 1. Calcule le point exact où le raycast de la caméra atterrit
        Ray ray = new Ray(mainCamera.transform.position, mainCamera.transform.forward);
        Vector3 targetPoint = ray.GetPoint(aimDistance);

        if (Physics.Raycast(ray, out RaycastHit hit, aimDistance, aimLayerMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= minAimDistance)
                targetPoint = hit.point;
            else
                targetPoint = ray.GetPoint(minAimDistance);
        }

        // 2. Oriente l'arme vers ce targetPoint (en gardant le "haut" aligné sur la caméra)
        Vector3 direction = targetPoint - _currentModel.transform.position;
        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion lookRot = Quaternion.LookRotation(direction, mainCamera.transform.up);
            _currentModel.transform.rotation = lookRot * Quaternion.Euler(_currentItem.handRotationOffset);
        }
    }

    // À appeler aussi depuis HotbarController quand on change de case
    public void RefreshHeldItem()
    {
        if (hotbar == null || playerInventory == null || handPoint == null) return;

        InventorySlot slot = hotbar.GetSelectedSlot();
        ItemData newItem = (slot != null && !slot.IsEmpty) ? slot.item : null;

        // Si c'est déjà le même objet affiché, on ne recrée rien
        if (newItem == _currentItem) return;

        // Supprime l'ancien modèle
        if (_currentModel != null)
        {
            Destroy(_currentModel);
            _currentModel = null;
        }

        _currentItem = newItem;

        // Instancie le nouveau modèle s'il y en a un
        if (_currentItem != null && _currentItem.handPrefab != null)
        {
            _currentModel = Instantiate(_currentItem.handPrefab, handPoint);
            _currentModel.transform.localPosition = _currentItem.handPositionOffset;
            _currentModel.transform.localEulerAngles = _currentItem.handRotationOffset;

            // Désactive les colliders et la physique du modèle tenu en main
            foreach (var col in _currentModel.GetComponentsInChildren<Collider>())
                col.enabled = false;
            foreach (var rb in _currentModel.GetComponentsInChildren<Rigidbody>())
                rb.isKinematic = true;
        }
    }

    // Appelé par PlayerInputHandler lors du clic gauche
    public void UseHeldItem(PlayerMovement player)
    {
        if (player == null || player.GetIsPiloting() || player.GetIsInventoryOpen()) return;
        if (hotbar == null || playerInventory == null) return;

        InventorySlot slot = hotbar.GetSelectedSlot();
        if (slot == null || slot.IsEmpty) return;

        bool used = false;

        // 1. Si le prefab 3D en main possède un script IUsable (lampe, scanner, etc.)
        if (_currentModel != null && _currentModel.TryGetComponent(out IUsable usable))
        {
            used = usable.Use(player);
        }
        // 2. Sinon, on utilise la méthode de l'asset ItemData (consommables, etc.)
        else
        {
            used = slot.item.Use(player);
        }

        if (used && slot.item.consumeOnUse)
        {
            slot.amount--;
            if (slot.amount <= 0) slot.Clear();
            playerInventory.NotifyChanged();
        }
    }
    
    public void StartUseHeldItem(PlayerMovement player)
    {
        _isUsingItem = true;
        UseHeldItem(player);
    }

    public void StopUseHeldItem(PlayerMovement player)
    {
        _isUsingItem = false;
        if (_currentModel != null && _currentModel.TryGetComponent(out IUsable usable))
        {
            usable.OnUseRelease(player);
        }
    }
}