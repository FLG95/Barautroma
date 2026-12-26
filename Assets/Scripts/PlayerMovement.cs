using NUnit.Framework.Internal.Filters;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Player Movement")] [SerializeField]
    private float walkspeed = 5f;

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

    private MovementState movementState;

    private enum MovementState
    {
        walking,
        sprinting,
        air,

    }

    private bool _isSprinting;
    private bool _isSwimming;

    private Vector3 movedirection;

    [Header("Submarine Piloting")] [SerializeField]
    private SubmarineNavigation activeSubmarine;

    [SerializeField] private SubmarineNavigation nearbySubmarine;
    [SerializeField] private SubmarineNavigation boardedSubmarine;
    [SerializeField] private float maxRayDistance = 5f;

    private Vector2 _pointerScreenPos;

    [SerializeField] private bool _isPiloting = false;
    [SerializeField] private bool _isHoldingNavigate = false;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform cameraHeadPos;

    private Vector3 _localSubPos;
    private bool _hasLocalSubPos;
    private float _lastVisualSubYaw;
    private bool _hasLastVisualSubYaw;

    private CameraController _cameraController;
    private Vector3 _localVelocity;
    private float _pilotingLocalPitch;
    private float _pilotingLocalYaw;

    private SubmarineRoom _currentRoom;

    private UnderwaterEnvironmentController _underwaterEnvironmentController;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;

        _cameraController = GetComponent<CameraController>();
        _underwaterEnvironmentController = GetComponent<UnderwaterEnvironmentController>();

    }

    private void Update()
    {
        if (boardedSubmarine == null)
        {
            _underwaterEnvironmentController.SetIsInsideSubmarine(false);
        }
        else
        {
            _underwaterEnvironmentController.SetIsInsideSubmarine(true);
        }

        if (_isPiloting && _isHoldingNavigate && activeSubmarine != null && mainCamera != null)
        {
            Ray ray = mainCamera.ScreenPointToRay(_pointerScreenPos);
            activeSubmarine.UpdateScreenInputFromRay(ray, maxRayDistance);

        }

        //Sync player rot with sub if piloting or with world if not
        if (_isPiloting && activeSubmarine != null)
        {
            _cameraController.SetSeatedInSubmarine(
                activeSubmarine.GetSubTransform().rotation,
                _pilotingLocalPitch,
                _pilotingLocalYaw
            );
        }
        else if (boardedSubmarine != null)
        {
            float visualSubYaw = boardedSubmarine.GetSubTransform().eulerAngles.y;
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
        float groundMargin = (!_isExitingSlope && _localVelocity.y <= 0f) ? 0.15f : 0.03f;
        float castDistance = (playerHeight * 0.5f) - 0.35f + groundMargin;
        if (!_isSwimming)
        {
            _isGrounded = Physics.SphereCast(_rb.position, 0.35f, Vector3.down, out _, castDistance, groundLayerMask,
                QueryTriggerInteraction.Ignore);
        }

        if (_isPiloting)
        {
            _localVelocity = Vector3.zero;
            _hasLocalSubPos = false;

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

        if (boardedSubmarine != null)
        {
            Rigidbody subRb = boardedSubmarine.GetSubRigidbody();
            Transform subTransform = boardedSubmarine.GetSubTransform();
            float dt = Time.fixedDeltaTime;


            // 1. Vitesses exactes à la fin du pas physique
            Vector3 predictedSubVel = boardedSubmarine.GetPredictedLinearVelocity(dt);
            Vector3 predictedSubAngVel = boardedSubmarine.GetPredictedAngularVelocity(dt);

            // 2. Rotation exacte autour de l'axe instantané (AngleAxis) et du VRAI centre de masse (worldCenterOfMass)
            Quaternion currentSubRot = subRb.rotation;
            float angleDeg = predictedSubAngVel.magnitude * Mathf.Rad2Deg * dt;
            Quaternion deltaRot = angleDeg > 1e-6f
                ? Quaternion.AngleAxis(angleDeg, predictedSubAngVel.normalized)
                : Quaternion.identity;
            Quaternion nextSubRot = deltaRot * currentSubRot;

            Vector3 currentCenterOfMass = subRb.worldCenterOfMass;
            Vector3 nextCenterOfMass = currentCenterOfMass + predictedSubVel * dt;

            // 3. Position locale réelle actuelle du joueur dans le repère du sous-marin
            Vector3 actualLocalPos = Quaternion.Inverse(currentSubRot) * (_rb.position - currentCenterOfMass);

            if (!_hasLocalSubPos)
            {
                _localSubPos = actualLocalPos;
                _hasLocalSubPos = true;
            }
            else
            {
                Vector3 drift = actualLocalPos - _localSubPos;

                // Resynchronise Y librement si au sol (le sol porte le joueur)
                if (!_isSwimming && _isGrounded && _localVelocity.y <= 0f && !_isExitingSlope)
                {
                    _localSubPos.y = actualLocalPos.y;
                }
                // En nage, si un plafond ou un plancher bloque le joueur sur Y, on resynchronise aussi
                else if (_isSwimming && Mathf.Abs(drift.y) > 0.05f)
                {
                    _localSubPos.y = actualLocalPos.y;
                }

                // Ne resynchronise X et Z que lors d'un VRAI choc/mur (écart horizontal > 5 cm)
                float horizDriftSqr = drift.x * drift.x + drift.z * drift.z;
                if (horizDriftSqr > 0.0025f)
                {
                    _localSubPos.x = actualLocalPos.x;
                    _localSubPos.z = actualLocalPos.z;
                }
            }

            // 4. Gravité locale
            if (_isSwimming)
            {
                // Pas de gravité en nage
            }
            else if (_isGrounded && _localVelocity.y <= 0f && !_isExitingSlope)
            {
                _localVelocity.y = -1.5f;
            }
            else if (!OnSlope() || _isExitingSlope)
            {
                _localVelocity.y += Physics.gravity.y * dt;
            }

            // 5. Déplacement et freinage local
            ApplyLocalMovement(subTransform);
            ApplyLocalDragAndSpeedControl();

            // 6. Position monde exacte à la fin du pas physique
            _localSubPos += _localVelocity * dt;
            Vector3 targetWorldPos = nextCenterOfMass + (nextSubRot * _localSubPos);
            _rb.linearVelocity = (targetWorldPos - _rb.position) / dt;
        }
        else
        {
            _hasLocalSubPos = false;
            MovePlayer();
            SpeedControl();
            MovementStateHandler();
        }
    }

    private void ApplyLocalMovement(Transform subTransform)
    {
        // On désactive le damping global de Unity (on gère le freinage en local juste après)
        _rb.linearDamping = 0f;
        _rb.useGravity = false;
        
        if (_isSwimming)
        {
            _moveSpeed = _isSprinting ? swimSprintSpeed : swimSpeed;

            Vector3 worldSwimDir = cameraTransform.forward * _moveInput.y + cameraTransform.right * _moveInput.x;
            Vector3 localSwimDir = subTransform.InverseTransformDirection(worldSwimDir);

            float verticalDir = 0f;
            if (_isSwimmingUp) verticalDir += 1f;
            if (_isSwimmingDown) verticalDir -= 1f;
            localSwimDir.y += verticalDir;

            if (localSwimDir.sqrMagnitude > 0.001f)
                _localVelocity += localSwimDir.normalized * (_moveSpeed * 10f * Time.fixedDeltaTime);

            return;
        }
        
        _moveSpeed = _isSprinting ? runspeed : walkspeed;

        // Convertit la direction de marche (orientation.forward / right) dans le repère local du sous-marin
        Vector3 worldMoveDir = orientation.forward * _moveInput.y + orientation.right * _moveInput.x;
        Vector3 localMoveDir = subTransform.InverseTransformDirection(worldMoveDir).normalized;

        if (OnSlope() && !_isExitingSlope)
        {
            Vector3 localSlopeNormal = subTransform.InverseTransformDirection(slopeHit.normal);
            Vector3 slopeMoveDir = Vector3.ProjectOnPlane(localMoveDir, localSlopeNormal).normalized;
            _localVelocity += slopeMoveDir * (_moveSpeed * 20f * Time.fixedDeltaTime);

            if (_localVelocity.y > 0f)
                _localVelocity.y -= 80f * Time.fixedDeltaTime;
        }
        else if (_isGrounded)
        {
            _localVelocity += localMoveDir * (_moveSpeed * 10f * Time.fixedDeltaTime);
        }
        else
        {
            _localVelocity += localMoveDir * (_moveSpeed * 10f * airMultiplier * Time.fixedDeltaTime);
        }
    }

    private void ApplyLocalDragAndSpeedControl()
    {
        if (_isSwimming)
        {
            _localVelocity = Vector3.Lerp(_localVelocity, Vector3.zero, waterDrag * Time.fixedDeltaTime);
            if (_moveInput.sqrMagnitude < 0.01f && !_isSwimmingUp && !_isSwimmingDown && _localVelocity.sqrMagnitude < 0.0025f)
                _localVelocity = Vector3.zero;

            if (_localVelocity.magnitude > _moveSpeed)
                _localVelocity = _localVelocity.normalized * _moveSpeed;

            return;
        }
        
        // 1. Freinage horizontal (X et Z locaux uniquement, jamais sur Y pour ne pas freiner le saut/chute)
        if (_isGrounded)
        {
            Vector2 flatLocalVel = new Vector2(_localVelocity.x, _localVelocity.z);
            flatLocalVel = Vector2.Lerp(flatLocalVel, Vector2.zero, groundDrag * Time.fixedDeltaTime);

            if (_moveInput.sqrMagnitude < 0.01f && flatLocalVel.sqrMagnitude < 0.0025f)
                flatLocalVel = Vector2.zero;

            _localVelocity.x = flatLocalVel.x;
            _localVelocity.z = flatLocalVel.y;
        }

        // 2. Limitation de vitesse maximale dans le repère du sous-marin
        if (OnSlope() && !_isExitingSlope)
        {
            if (_localVelocity.magnitude > _moveSpeed)
                _localVelocity = _localVelocity.normalized * _moveSpeed;
        }
        else
        {
            Vector2 flatLocalVel = new Vector2(_localVelocity.x, _localVelocity.z);
            if (flatLocalVel.magnitude > _moveSpeed)
            {
                flatLocalVel = flatLocalVel.normalized * _moveSpeed;
                _localVelocity.x = flatLocalVel.x;
                _localVelocity.z = flatLocalVel.y;
            }
        }
    }


    public void OnMove(InputAction.CallbackContext context)
    {
        if (_isInventoryOpen)
        {
            _moveInput = Vector2.zero;
            return;
        }

        _moveInput = context.ReadValue<Vector2>();
        if (_isPiloting)
        {
            activeSubmarine.SetForwardInput(_moveInput.y);
        }
    }

    private void MovementStateHandler()
    {

        if (_isGrounded && !_isSprinting && !_isSwimming)
        {
            movementState = MovementState.walking;
            _rb.linearDamping = groundDrag;
            _moveSpeed = walkspeed;
            _rb.useGravity = !OnSlope();

        }
        else if (_isGrounded && _isSprinting && !_isSwimming)
        {
            movementState = MovementState.sprinting;
            _rb.linearDamping = groundDrag;
            _moveSpeed = runspeed;
            _rb.useGravity = !OnSlope();

        }
        else if (!_isGrounded && !_isSwimming)
        {
            movementState = MovementState.air;
            _rb.linearDamping = 0;
            _rb.useGravity = !OnSlope();


        }
        else if (_isSwimming)
        {
            if (_isSprinting)
            {
                _moveSpeed = swimSprintSpeed;
            }
            else
            {
                _moveSpeed = swimSpeed;

            }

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
        // On sub not moving
        if (boardedSubmarine != null && _isGrounded && _moveInput.sqrMagnitude < 0.01f)
        {
            Vector3 subVel = boardedSubmarine.GetCurrentVelocity();
            Vector3 relVel = _rb.linearVelocity - subVel;
            Vector3 dampedRelXZ = Vector3.Lerp(new Vector3(relVel.x, 0f, relVel.z), Vector3.zero,
                groundDrag * Time.fixedDeltaTime);
            _rb.linearVelocity = new Vector3(subVel.x + dampedRelXZ.x, _rb.linearVelocity.y, subVel.z + dampedRelXZ.z);
        }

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

        //not swimming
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
        else if (!_isGrounded)
        {
            _rb.AddForce(movedirection.normalized * (_moveSpeed * 10f * airMultiplier), ForceMode.Force);
        }
    }


    private void SpeedControl()
    {

        Vector3 subVel = (boardedSubmarine != null && !_isSwimming)
            ? boardedSubmarine.GetCurrentVelocity()
            : Vector3.zero;
        Vector3 relativeVel = _rb.linearVelocity - subVel;

        if (_isSwimming)
        {
            if (_rb.linearVelocity.magnitude > _moveSpeed)
            {
                _rb.linearVelocity = _rb.linearVelocity.normalized * _moveSpeed;
            }

            return;
        }

        // On Slope
        if (OnSlope() && !_isExitingSlope)
        {
            if (_rb.linearVelocity.magnitude > _moveSpeed)
                _rb.linearVelocity = _rb.linearVelocity = subVel + (relativeVel.normalized * _moveSpeed);

        }
        // Not On Slope
        else
        {
            Vector3 flatRelVel = new Vector3(relativeVel.x, 0f, relativeVel.z);
            if (flatRelVel.magnitude > _moveSpeed)
            {
                Vector3 limitedFlat = flatRelVel.normalized * _moveSpeed;
                // On conserve _rb.linearVelocity.y intact pour ne jamais casser le saut ni la gravité
                _rb.linearVelocity =
                    new Vector3(subVel.x + limitedFlat.x, _rb.linearVelocity.y, subVel.z + limitedFlat.z);
            }
        }
    }

    public void OnJump(InputAction.CallbackContext context)
    {
        if (_isInventoryOpen) return;

        if (_isSwimming)
        {
            if (context.performed) _isSwimmingUp = true;
            else if (context.canceled) _isSwimmingUp = false;
        }
        else if (context.performed && _isGrounded && _readyToJump)
        {
            _readyToJump = false;
            Jump();
            Invoke(nameof(ResetJump), jumpCooldown);
        }
    }

    private void Jump()
    {
        _isExitingSlope = true;

        if (boardedSubmarine != null && !_isSwimming)
        {
            // Ajuste le multiplicateur (ex: 0.65f) pour que la hauteur du saut à bord soit identique à celle au sol
            _localVelocity.y = jumpForce * 0.65f;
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

    public void OnSprint(InputAction.CallbackContext context)
    {
        if (_isInventoryOpen)
        {
            _isSprinting = false;
            return;
        }

        if (context.performed) _isSprinting = true;
        else if (context.canceled) _isSprinting = false;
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


    public void OnCrouch(InputAction.CallbackContext context)
    {
        if (_isInventoryOpen)
        {
            _isSwimmingDown = false;
            return;
        }

        if (_isSwimming)
        {
            if (context.performed) _isSwimmingDown = true;
            else if (context.canceled) _isSwimmingDown = false;
        }
    }

    public void ClimbLadder(Transform destination)
    {
        if (_isInteracting)
        {
            _isInteracting = false;
            _rb.position = destination.position;
        }
    }

    public void OnInterract(InputAction.CallbackContext context)
    {
        _isInteracting = context.performed;

        if (context.performed)
        {
            if (_isPiloting)
            {
                // Quitter le pilotage même si le collider a bougé
                TogglePiloting(null);
            }
            else if (nearbySubmarine != null)
            {
                TogglePiloting(nearbySubmarine);
            }
            else
            {
                _isInteracting = true;
            }
        }
        else if (context.canceled)
        {
            _isInteracting = false;
        }
    }

    public void OnMousePosition(InputAction.CallbackContext context)
    {
        _pointerScreenPos = context.ReadValue<Vector2>();
    }

    public void OnLeftClick(InputAction.CallbackContext context)
    {
        if (!_isPiloting) return;

        if (context.performed)
        {
            _isHoldingNavigate = true;
        }
        else if (context.canceled)
        {
            _isHoldingNavigate = false;
        }
    }

    public void OnRightClick(InputAction.CallbackContext context)
    {
        if (_isPiloting && context.performed && activeSubmarine != null)
        {
            activeSubmarine.CancelNavigation();
        }
    }

    public void OnFloodingSubmarine(InputAction.CallbackContext context)
    {
        if (!context.performed || boardedSubmarine == null) return;

        if (_currentRoom == null) return;

        _currentRoom.SetIsFlooding(!_currentRoom.GetIsFlooding());
    }

    // Call this when interacting with the submarine's helm/console
    public void TogglePiloting(SubmarineNavigation submarine)
    {
        _isPiloting = !_isPiloting;
        activeSubmarine = _isPiloting ? submarine : null;
        _isHoldingNavigate = false;
        Cursor.lockState = _isPiloting ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = _isPiloting;

        if (_isPiloting && submarine != null)
        {
            _moveInput = Vector2.zero;
            _localVelocity = Vector3.zero;

            Transform helmPos = submarine.GetPlayerPos();
            Transform subTransform = submarine.GetSubTransform();
            Rigidbody subRb = submarine.GetSubRigidbody();

            transform.position = helmPos.position;
            _rb.position = helmPos.position;
            _rb.linearVelocity = subRb.GetPointVelocity(helmPos.position);
            _rb.angularVelocity = Vector3.zero;

            // Calcule la direction vers l'écran dans le repère LOCAL du sous-marin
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
            // 1. Redresse la capsule physique à la verticale EN PREMIER
            _rb.rotation = Quaternion.identity;
            _rb.angularVelocity = Vector3.zero;
            transform.rotation = Quaternion.identity;

            // 2. Aligne la caméra et le modèle visuel sur le cap monde actuel sans saut
            _cameraController.ExitSeatedMode();

            // 3. Synchronise immédiatement _lastVisualSubYaw pour que yawDelta == 0 au prochain Update()
            _lastVisualSubYaw = boardedSubmarine.GetSubTransform().eulerAngles.y;
            _hasLastVisualSubYaw = true;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    public void SetNearbySubmarine(SubmarineNavigation submarine)
    {
        nearbySubmarine = submarine;
    }

    public bool GetIsPiloting()
    {
        return _isPiloting;
    }

    public void SetBoardedSubmarine(SubmarineNavigation sub)
    {
        if (boardedSubmarine != null && sub == null && _rb != null)
        {
            _rb.linearVelocity = boardedSubmarine.GetSubTransform().TransformDirection(_localVelocity);
        }

        boardedSubmarine = sub;
        _hasLocalSubPos = false;
        _hasLastVisualSubYaw = false;
        
        // Synchronisation immédiate (évite la frame de décalage avec Update/FixedUpdate)
        if (_underwaterEnvironmentController != null)
            _underwaterEnvironmentController.SetIsInsideSubmarine(sub != null);

        if (sub == null)
            _isSwimming = true; // Dehors = dans l'océan immédiatement
    }

    private bool IsFlooded()
    {
        // Dehors (pas à bord d'un sous-marin) = dans l'océan -> toujours sous l'eau
        if (boardedSubmarine == null) return true;

        // À bord mais pas dans un trigger de salle valide -> sec par défaut (évite la NullReferenceException)
        if (_currentRoom == null) return false;

        if (_currentRoom.floodLevel > 0.001f)
        {
            float waterY = _currentRoom.GetWaterWorldY(transform.position); // ou transform.position
            float playerMiddleY = _rb != null ? _rb.position.y : transform.position.y;
            return waterY >= playerMiddleY;
        }

        return false;
    }

    public void SetSubmarineRoom(SubmarineRoom subRoom)
    {
        _currentRoom = subRoom;
        
    }

    public void ClearCurrentRoom(SubmarineRoom room)
    {
        // Évite d'effacer la nouvelle salle si le joueur chevauche deux triggers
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

}