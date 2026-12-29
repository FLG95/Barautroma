using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(SubmarinePassenger))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Player Movement")]
    [SerializeField] private float walkspeed = 5f;
    [SerializeField] private float runspeed = 7f;
    [SerializeField] private float swimSpeed = 2f;
    [SerializeField] private float swimSprintSpeed = 3f;
    [SerializeField] private float jumpForce = 5f;
    [SerializeField] private float jumpCooldown = 0.25f;
    [SerializeField] private float airMultiplier = 0.4f;
    [SerializeField] private float groundDrag = 5f;
    [SerializeField] private float waterDrag = 3f;
    [SerializeField] private float maxSlopeAngle = 45f;

    private float _moveSpeed = 5f;
    private RaycastHit slopeHit;

    [SerializeField] private float playerHeight = 2f;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Transform orientation;
    [SerializeField] private LayerMask groundLayerMask;

    private Rigidbody _rb;
    private Vector2 _moveInput;

    private bool _readyToJump = true;
    private bool _isGrounded;
    private bool _isExitingSlope;

    private bool _isSwimmingUp;
    private bool _isSwimmingDown;
    private bool _isInteracting;
    private bool _isInventoryOpen;
    
    private readonly System.Collections.Generic.List<SubmarineRoom> _activeRooms = new();
    
    private bool _isSprinting;
    private bool _isSwimming;
    private Vector3 movedirection;

    [Header("Submarine Piloting")]
    [SerializeField] private SubmarineNavigation activeSubmarine;
    [SerializeField] private float maxRayDistance = 5f;

    [Header("Interaction Raycast")]
    [SerializeField] private float interactDistance = 3.5f;
    [SerializeField] private LayerMask interactLayerMask = ~0; // Tout par défaut
    
    private Vector2 _pointerScreenPos;

    [SerializeField] private bool _isPiloting = false;
    [SerializeField] private bool _isHoldingNavigate = false;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform cameraHeadPos;
    
    private float _lastVisualSubYaw;
    private bool _hasLastVisualSubYaw;

    private CameraController _cameraController;
    private float _pilotingLocalPitch;
    private float _pilotingLocalYaw;

    private SubmarineRoom _currentRoom;
    private UnderwaterEnvironmentController _underwaterEnvironmentController;
    private InventoryUIManager _inventoryUIManager;
    private SubmarinePassenger _passenger;
    
    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;

        _cameraController = GetComponent<CameraController>();
        _underwaterEnvironmentController = GetComponent<UnderwaterEnvironmentController>();
        _inventoryUIManager = FindAnyObjectByType<InventoryUIManager>();
        _passenger = GetComponent<SubmarinePassenger>();
    }

    private void Update()
    {
        UpdateInteractionPrompt();
        
        _underwaterEnvironmentController.SetIsInsideSubmarine(_passenger.IsBoarded);

        if (_isPiloting && _isHoldingNavigate && activeSubmarine != null && mainCamera != null)
        {
            Ray ray = mainCamera.ScreenPointToRay(_pointerScreenPos);
            activeSubmarine.UpdateScreenInputFromRay(ray, maxRayDistance);
        }

        // Sync player rot with sub if piloting or with world if not
        if (_isPiloting && activeSubmarine != null)
        {
            _cameraController.SetSeatedInSubmarine(
                activeSubmarine.GetSubTransform().rotation,
                _pilotingLocalPitch,
                _pilotingLocalYaw
            );
        }
        else if (_passenger.IsBoarded)
        {
            float visualSubYaw = _passenger.BoardedSubmarine.GetSubTransform().eulerAngles.y;
            if (!_hasLastVisualSubYaw)
            {
                _lastVisualSubYaw = visualSubYaw;
                _hasLastVisualSubYaw = true;
            }

            float yawDelta = Mathf.DeltaAngle(_lastVisualSubYaw, visualSubYaw);
            _lastVisualSubYaw = visualSubYaw;
            _cameraController.AddExternalYaw(yawDelta);
        }
        else
        {
            _hasLastVisualSubYaw = false;
        }
    }

    private void FixedUpdate()
    {
        float groundMargin = (!_isExitingSlope && _passenger.LocalVelocity.y <= 0f) ? 0.15f : 0.03f;
        float castDistance = (playerHeight * 0.5f) - 0.35f + groundMargin;
        if (!_isSwimming)
        {
            _isGrounded = Physics.SphereCast(_rb.position, 0.35f, Vector3.down, out _, castDistance, groundLayerMask,
                QueryTriggerInteraction.Ignore);
        }

        if (_isPiloting)
        {
            _passenger.ResetLocalTracking();

            if (activeSubmarine != null && activeSubmarine.GetPlayerPos() != null)
            {
                Transform helmPos = activeSubmarine.GetPlayerPos();
                Transform subTransform = activeSubmarine.GetSubTransform();
                Rigidbody subRb = activeSubmarine.GetSubRigidbody();
                float dt = Time.fixedDeltaTime;

                Quaternion currentSubRot = subRb.rotation;
                Quaternion nextSubRot = Quaternion.Euler(subRb.angularVelocity * (Mathf.Rad2Deg * dt)) * currentSubRot;

                Vector3 localHelmOffset = subTransform.InverseTransformPoint(helmPos.position);
                Vector3 nextPhysHelmPos = (subRb.position + subRb.linearVelocity * dt) + (nextSubRot * localHelmOffset);
                _rb.linearVelocity = (nextPhysHelmPos - _rb.position) / dt;

                _rb.MoveRotation(nextSubRot);
            }

            return;
        }

        _isSwimming = IsFlooded();
        if (!_isSwimming)
        {
            _isSwimmingUp = false;
            _isSwimmingDown = false;
        }

        if (_passenger.IsBoarded)
        {
            // Gravité locale
            Vector3 vel = _passenger.LocalVelocity;
            if (!_isSwimming)
            {
                if (_isGrounded && vel.y <= 0f && !_isExitingSlope)
                    vel.y = -1.5f;
                else if (!OnSlope() || _isExitingSlope)
                    vel.y += Physics.gravity.y * Time.fixedDeltaTime;
                _passenger.LocalVelocity = vel;
            }

            // Déplacement et freinage local
            ApplyLocalMovement();
            ApplyLocalDragAndSpeedControl();

            // Application physique par rapport au sous-marin
            bool allowFreeYResync = !_isSwimming && _isGrounded && _passenger.LocalVelocity.y <= 0f && !_isExitingSlope;
            _passenger.ApplySubmarinePhysics(allowFreeYResync);
        }
        else
        {
            MovePlayer();
            SpeedControl();
            MovementStateHandler();
        }
    }

    private void ApplyLocalMovement()
    {
        _rb.linearDamping = 0f;
        _rb.useGravity = false;
        Vector3 vel = _passenger.LocalVelocity;
        if (_isSwimming)
        {
            _moveSpeed = _isSprinting ? swimSprintSpeed : swimSpeed;

            Vector3 worldSwimDir = cameraTransform.forward * _moveInput.y + cameraTransform.right * _moveInput.x;
            Vector3 localSwimDir = _passenger.InverseTransformDirection(worldSwimDir);

            float verticalDir = 0f;
            if (_isSwimmingUp) verticalDir += 1f;
            if (_isSwimmingDown) verticalDir -= 1f;
            localSwimDir.y += verticalDir;

            if (localSwimDir.sqrMagnitude > 0.001f)
                vel += localSwimDir.normalized * (_moveSpeed * 10f * Time.fixedDeltaTime);
            _passenger.LocalVelocity = vel;
            return;
        }

        _moveSpeed = _isSprinting ? runspeed : walkspeed;

        Vector3 worldMoveDir = orientation.forward * _moveInput.y + orientation.right * _moveInput.x;
        Vector3 localMoveDir = _passenger.InverseTransformDirection(worldMoveDir).normalized;

        if (OnSlope() && !_isExitingSlope)
        {
            Vector3 localSlopeNormal = _passenger.InverseTransformDirection(slopeHit.normal);
            Vector3 slopeMoveDir = Vector3.ProjectOnPlane(localMoveDir, localSlopeNormal).normalized;
            vel += slopeMoveDir * (_moveSpeed * 20f * Time.fixedDeltaTime);

            if (vel.y > 0f)
                vel.y -= 80f * Time.fixedDeltaTime;
        }
        else if (_isGrounded)
        {
            vel += localMoveDir * (_moveSpeed * 10f * Time.fixedDeltaTime);
        }
        else
        {
            vel += localMoveDir * (_moveSpeed * 10f * airMultiplier * Time.fixedDeltaTime);
        }
        _passenger.LocalVelocity = vel;
    }

    private void ApplyLocalDragAndSpeedControl()
    {
        Vector3 vel = _passenger.LocalVelocity;

        if (_isSwimming)
        {
            vel = Vector3.Lerp(vel, Vector3.zero, waterDrag * Time.fixedDeltaTime);
            if (_moveInput.sqrMagnitude < 0.01f && !_isSwimmingUp && !_isSwimmingDown && vel.sqrMagnitude < 0.0025f)
                vel = Vector3.zero;

            if (vel.magnitude > _moveSpeed)
                vel = vel.normalized * _moveSpeed;

            _passenger.LocalVelocity = vel;
            return;
        }

        if (_isGrounded)
        {
            Vector2 flatLocalVel = new Vector2(vel.x, vel.z);
            flatLocalVel = Vector2.Lerp(flatLocalVel, Vector2.zero, groundDrag * Time.fixedDeltaTime);

            if (_moveInput.sqrMagnitude < 0.01f && flatLocalVel.sqrMagnitude < 0.0025f)
                flatLocalVel = Vector2.zero;

            vel.x = flatLocalVel.x;
            vel.z = flatLocalVel.y;
        }

        if (OnSlope() && !_isExitingSlope)
        {
            if (vel.magnitude > _moveSpeed)
                vel = vel.normalized * _moveSpeed;
        }
        else
        {
            Vector2 flatLocalVel = new Vector2(vel.x, vel.z);
            if (flatLocalVel.magnitude > _moveSpeed)
            {
                flatLocalVel = flatLocalVel.normalized * _moveSpeed;
                vel.x = flatLocalVel.x;
                vel.z = flatLocalVel.y;
            }
        }
        _passenger.LocalVelocity = vel;
    }

    private void MovementStateHandler()
    {
        if (_isGrounded && !_isSprinting && !_isSwimming)
        {
            _rb.linearDamping = groundDrag;
            _moveSpeed = walkspeed;
            _rb.useGravity = !OnSlope();
        }
        else if (_isGrounded && _isSprinting && !_isSwimming)
        {
            _rb.linearDamping = groundDrag;
            _moveSpeed = runspeed;
            _rb.useGravity = !OnSlope();
        }
        else if (!_isGrounded && !_isSwimming)
        {
            _rb.linearDamping = 0;
            _rb.useGravity = !OnSlope();
        }
        else if (_isSwimming)
        {
            _moveSpeed = _isSprinting ? swimSprintSpeed : swimSpeed;
            _rb.useGravity = false;
            _rb.linearDamping = waterDrag;
        }
    }

    public void SetIsSwimming(bool value)
    {
        _isSwimming = value;
    }

    private void MovePlayer()
    {
        
        if (_isSwimming)
        {
            Vector3 swimDirection = cameraTransform.forward * _moveInput.y + cameraTransform.right * _moveInput.x;
            _rb.AddForce(swimDirection.normalized * (_moveSpeed * 20f), ForceMode.Force);

            float verticalDir = 0f;
            if (_isSwimmingUp) verticalDir += 1f;
            if (_isSwimmingDown) verticalDir -= 1f;

            _rb.AddForce(Vector3.up * (verticalDir * _moveSpeed * 20f), ForceMode.Force);
            return;
        }

        movedirection = orientation.forward * _moveInput.y + orientation.right * _moveInput.x;

        if (OnSlope() && !_isExitingSlope)
        {
            _rb.AddForce(Vector3.ProjectOnPlane(movedirection, slopeHit.normal).normalized * (_moveSpeed * 20f),
                ForceMode.Force);
            if (_rb.linearVelocity.y > 0f)
            {
                _rb.AddForce(Vector3.down * 80f, ForceMode.Force);
            }
        }

        if (_isGrounded)
        {
            _rb.AddForce(movedirection.normalized * (_moveSpeed * 10f), ForceMode.Force);
        }
        else
        {
            _rb.AddForce(movedirection.normalized * (_moveSpeed * 10f * airMultiplier), ForceMode.Force);
        }
    }

    private void SpeedControl()
    {
       

        if (_isSwimming)
        {
            if (_rb.linearVelocity.magnitude > _moveSpeed)
            {
                _rb.linearVelocity = _rb.linearVelocity.normalized * _moveSpeed;
            }
            return;
        }

        if (OnSlope() && !_isExitingSlope)
        {
            if (_rb.linearVelocity.magnitude > _moveSpeed)
                _rb.linearVelocity = _rb.linearVelocity.normalized * _moveSpeed;
            
        }
        else
        {
            Vector3 flatVel = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
            if (flatVel.magnitude > _moveSpeed)
            {
                Vector3 limitedFlat = flatVel.normalized * _moveSpeed;
                _rb.linearVelocity = new Vector3(limitedFlat.x, _rb.linearVelocity.y, limitedFlat.z);
            }
        }
    }

    private void Jump()
    {
        _isExitingSlope = true;

        if (_passenger.IsBoarded && !_isSwimming)
        {
            Vector3 vel = _passenger.LocalVelocity;
            vel.y = jumpForce * 0.65f;
            _passenger.LocalVelocity = vel;
        }
        else
        {
            _rb.linearVelocity = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
            _rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
        }
    }

    private void ResetJump()
    {
        _readyToJump = true;
        _isExitingSlope = false;
    }

    public bool OnSlope()
    {
        if (Physics.Raycast(_rb.position, Vector3.down, out slopeHit, playerHeight * 0.5f + 0.3f, groundLayerMask,
                QueryTriggerInteraction.Ignore))
        {
            float angle = Vector3.Angle(Vector3.up, slopeHit.normal);
            return angle < maxSlopeAngle && angle != 0;
        }

        return false;
    }

    public void ClimbLadder(Transform destination)
    {
        if (_isInteracting)
        {
            _isInteracting = false;
            _rb.position = destination.position;
            _passenger.ResetLocalTracking();
        }
    }

    // --- Méthodes appelées par PlayerInputHandler ---

    public void SetMoveInput(Vector2 input)
    {
        if (_isInventoryOpen)
        {
            _moveInput = Vector2.zero;
            return;
        }

        _moveInput = input;
        if (_isPiloting && activeSubmarine != null)
        {
            activeSubmarine.SetForwardInput(_moveInput.y);
        }
    }

    public void HandleJumpPerformed()
    {
        if (_isInventoryOpen) return;

        if (_isSwimming)
        {
            _isSwimmingUp = true;
        }
        else if (_isGrounded && _readyToJump)
        {
            _readyToJump = false;
            Jump();
            Invoke(nameof(ResetJump), jumpCooldown);
        }
    }

    public void HandleJumpCanceled()
    {
        if (_isSwimming)
            _isSwimmingUp = false;
    }

    public void SetSprinting(bool isSprinting)
    {
        if (_isInventoryOpen)
        {
            _isSprinting = false;
            return;
        }

        _isSprinting = isSprinting;
    }

    public void SetCrouching(bool isCrouching)
    {
        if (_isInventoryOpen)
        {
            _isSwimmingDown = false;
            return;
        }

        if (_isSwimming)
            _isSwimmingDown = isCrouching;
    }

    public void HandleInteractPerformed()
    {
        _isInteracting = true;

        // 1. Si un coffre est déjà ouvert, rappuyer sur Interact le ferme toujours
        if (_isInventoryOpen && _inventoryUIManager != null)
        {
            _inventoryUIManager.CloseChest();
            return;
        }

        // 2. Si on pilote le sous-marin, on quitte le pilotage
        if (_isPiloting)
        {
            TogglePiloting(null);
            return;
        }

        // 3. Raycast depuis le centre de la caméra
        if (mainCamera != null)
        {
            Ray ray = new Ray(mainCamera.transform.position, mainCamera.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, interactLayerMask, QueryTriggerInteraction.Ignore))
            {
                var interactable = hit.collider.GetComponentInParent<IInteractable>();
                if (interactable != null)
                {
                    interactable.Interact(this);
                }
            }
        }
        
    }
    public void HandleInteractCanceled()
    {
        _isInteracting = false;
    }

    public void SetPointerScreenPos(Vector2 screenPos)
    {
        _pointerScreenPos = screenPos;
    }

    public void SetHoldingNavigate(bool isHolding)
    {
        if (!_isPiloting) return;
        _isHoldingNavigate = isHolding;
    }

    public void CancelSubmarineNavigation()
    {
        if (_isPiloting && activeSubmarine != null)
        {
            activeSubmarine.CancelNavigation();
        }
    }

    public void ToggleRoomFlooding()
    {
        if (_passenger.IsBoarded || _currentRoom == null) return;
        _currentRoom.SetIsFlooding(!_currentRoom.GetIsFlooding());
    }

    // --- Sous-marin & État ---

    public void TogglePiloting(SubmarineNavigation submarine)
    {
        _isPiloting = !_isPiloting;
        activeSubmarine = _isPiloting ? submarine : null;
        _isHoldingNavigate = false;
        
        // Cache la croix pendant le pilotage, la réaffiche quand on quitte le siège
        if (_inventoryUIManager != null)
        {
            _inventoryUIManager.SetCrosshairVisible(!_isPiloting); 
            _inventoryUIManager.SetHotbarVisible(!_isPiloting);
        }
        
        Cursor.lockState = _isPiloting ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = _isPiloting;

        if (_isPiloting && submarine != null)
        {
            _moveInput = Vector2.zero;
            _passenger.ResetLocalTracking();
            
            Transform helmPos = submarine.GetPlayerPos();
            Transform subTransform = submarine.GetSubTransform();
            Rigidbody subRb = submarine.GetSubRigidbody();

            transform.position = helmPos.position;
            _rb.position = helmPos.position;
            _rb.linearVelocity = subRb.GetPointVelocity(helmPos.position);
            _rb.angularVelocity = Vector3.zero;

            Vector3 localEyePos = subTransform.InverseTransformPoint(helmPos.position) +
                                  Vector3.up * cameraHeadPos.localPosition.y;
            Vector3 localScreenPos = subTransform.InverseTransformPoint(submarine.GetScreenTransform().position);
            Vector3 localLookDir = (localScreenPos - localEyePos).normalized;

            _pilotingLocalYaw = Mathf.Atan2(localLookDir.x, localLookDir.z) * Mathf.Rad2Deg;
            float localHorizDist = new Vector2(localLookDir.x, localLookDir.z).magnitude;
            _pilotingLocalPitch = -Mathf.Atan2(localLookDir.y, localHorizDist) * Mathf.Rad2Deg;

            _cameraController.SetSeatedInSubmarine(subTransform.rotation, _pilotingLocalPitch, _pilotingLocalYaw);

            Physics.SyncTransforms();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            _cameraController.ExitSeatedMode();
            
            _rb.rotation = Quaternion.identity;
            _rb.angularVelocity = Vector3.zero;
            transform.rotation = Quaternion.identity;
            
            _lastVisualSubYaw = _passenger.BoardedSubmarine.GetSubTransform().eulerAngles.y;
            _hasLastVisualSubYaw = true;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    public bool GetIsPiloting()
    {
        return _isPiloting;
    }

    public void SetBoardedSubmarine(SubmarineNavigation sub)
    {
        _passenger.SetBoardedSubmarine(sub);
        _hasLastVisualSubYaw = false;

        if (_underwaterEnvironmentController != null)
            _underwaterEnvironmentController.SetIsInsideSubmarine(sub != null);

        if (sub == null)
            _isSwimming = true;
    }

    private bool IsFlooded()
    {
        if (!_passenger.IsBoarded) return true;
        if (_currentRoom == null) return false;

        if (_currentRoom.floodLevel > 0.001f)
        {
            float waterY = _currentRoom.GetWaterWorldY(transform.position);
            float playerMiddleY = _rb != null ? _rb.position.y : transform.position.y;
            return waterY >= playerMiddleY;
        }

        return false;
    }

    public void SetSubmarineRoom(SubmarineRoom subRoom)
    {
        if (subRoom == null) return;

        if (!_activeRooms.Contains(subRoom))
            _activeRooms.Add(subRoom);

        _currentRoom = subRoom;
    }

    public void ClearCurrentRoom(SubmarineRoom room)
    {
        _activeRooms.Remove(room);

        if (_activeRooms.Count > 0)
        {
            // On est toujours dans une autre salle du sous-marin !
            _currentRoom = _activeRooms[_activeRooms.Count - 1];
            return;
        }

        // On n'est vraiment plus dans AUCUNE salle -> on sort du sous-marin
        if (_currentRoom == room)
        {
            _currentRoom = null;
            _underwaterEnvironmentController.ClearCurrentRoom(room);
            SetBoardedSubmarine(null);
        }
    }

    public bool GetIsInteracting()
    {
        return _isInteracting;
    }

    public void SetInventoryOpen(bool isOpen)
    {
        _isInventoryOpen = isOpen;
        if (isOpen)
        {
            _moveInput = Vector2.zero;
            _isSprinting = false;
            _isSwimmingUp = false;
            _isSwimmingDown = false;
        }
    }

    public bool GetIsInventoryOpen()
    {
        return _isInventoryOpen;
    }

    public Camera GetMainCamera()
    {
        return mainCamera;
    }
    
    private void UpdateInteractionPrompt()
    {

        // Cache le texte si on pilote ou si un coffre est ouvert
        if (_isPiloting || _isInventoryOpen || mainCamera == null)
        {
            _inventoryUIManager.SetInteractionPrompt(null);
            return;
        }

        Ray ray = new Ray(mainCamera.transform.position, mainCamera.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, interactLayerMask, QueryTriggerInteraction.Ignore))
        {
            IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
            if (interactable != null)
            {
                _inventoryUIManager.SetInteractionPrompt(interactable.GetInteractText());
                return;
            }
        }

        _inventoryUIManager.SetInteractionPrompt(null);
    }
    
}