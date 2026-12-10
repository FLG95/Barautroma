using NUnit.Framework.Internal.Filters;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class PlayerMovement : MonoBehaviour
{
    
    [SerializeField]
    private float walkspeed = 5f;
    
    [SerializeField]
    private float runspeed = 7f;
    
    private float _moveSpeed = 5f;
    
    [SerializeField]
    private float swimSpeed = 2f;
    
    [SerializeField]
    private float swimSprintSpeed = 3f;
    
    [SerializeField] 
    private float jumpForce = 5f;

    [SerializeField]
    private float jumpCooldown = 0.25f;
    
    [SerializeField]
    private float airMultiplier = 0.4f;
    
    [SerializeField]
    private float groundDrag = 5f;
    
    [SerializeField]
    private float waterDrag = 3f;
    
    [SerializeField]
    private float maxSlopeAngle = 45f;

    private RaycastHit slopeHit;
    
    [SerializeField]
    private float playerHeight = 2f;
    
    
    [SerializeField]
    private Transform cameraTransform;

    [SerializeField]
    private Transform orientation;
    
    [SerializeField]
    private LayerMask groundLayerMask;
    
    private Rigidbody _rb;

    private Vector2 _moveInput;
    
    private bool _readyToJump = true;
    private bool _isGrounded;
    private bool _isExitingSlope;

    private bool _isSwimmingUp;
    private bool _isSwimmingDown;
    private bool _isInteracting;
    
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
    private float _pilotingLocalYawOffset;
    private float _lastSubYaw;
    private bool _hasLastSubYaw;
    
    [Header("Submarine Piloting")]
    [SerializeField] private SubmarineNavigation activeSubmarine;
    [SerializeField] private SubmarineNavigation nearbySubmarine;
    [SerializeField] private SubmarineNavigation boardedSubmarine;
    [SerializeField] private LayerMask navScreenLayerMask;
    [SerializeField] private float maxRayDistance = 5f;
    
    private Vector2 _pointerScreenPos;

    [SerializeField] private bool _isPiloting = false;
    [SerializeField] private bool _isHoldingNavigate = false;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform cameraHeadPos;

    private CameraController _cameraController;
    private Vector3 _localVelocity;
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        
        _cameraController = GetComponent<CameraController>();
        
        
    }

    private void Update()
    {
        if (_isPiloting && _isHoldingNavigate && activeSubmarine != null && mainCamera != null)
        {


            Ray ray = mainCamera.ScreenPointToRay(_pointerScreenPos);
            activeSubmarine.UpdateScreenInputFromRay(ray, maxRayDistance);

        }
        
    }

    private void FixedUpdate()
    {
        
    if (!_isSwimming)
    {
        _isGrounded = Physics.Raycast(_rb.position, Vector3.down, playerHeight * 0.5f + 0.2f, groundLayerMask);
    }

    if (_isPiloting)
    {
        _localVelocity = Vector3.zero;
        _hasLastSubYaw = false;

        if (activeSubmarine != null && activeSubmarine.GetPlayerPos() != null)
        {
            Transform helmPos = activeSubmarine.GetPlayerPos();
            Transform subTransform = activeSubmarine.GetSubTransform();
            Rigidbody subRb = activeSubmarine.GetSubRigidbody();
            float dt = Time.fixedDeltaTime;

            // 1. Prédit la rotation finale du sous-marin sur ce pas physique
            Quaternion currentSubRot = subRb.rotation;
            Quaternion deltaSubRot = Quaternion.Euler(subRb.angularVelocity * (Mathf.Rad2Deg * dt));
            Quaternion nextSubRot = deltaSubRot * currentSubRot;

            // 2. Maintient la position physique sur le siège (arc de cercle)
            Vector3 localHelmOffset = subTransform.InverseTransformPoint(helmPos.position);
            Vector3 nextPhysHelmPos = (subRb.position + subRb.linearVelocity * dt) + (nextSubRot * localHelmOffset);
            _rb.linearVelocity = (nextPhysHelmPos - _rb.position) / dt;

            // 3. Fait tourner la caméra et le visuel exactement avec le sous-marin
            float targetYaw = nextSubRot.eulerAngles.y + _pilotingLocalYawOffset;
            float yawDelta = Mathf.DeltaAngle(_cameraController.GetYawRotation(), targetYaw);
            _cameraController.AddExternalYaw(yawDelta);
        }
        return;
    }

    if (boardedSubmarine != null && !_isSwimming)
    {
        Rigidbody subRb = boardedSubmarine.GetSubRigidbody();
        float dt = Time.fixedDeltaTime;

        // 1. Utilise la rotation PHYSIQUE actuelle et prédit la rotation à la fin du pas physique (dt)
        Quaternion currentSubRot = subRb.rotation;
        Quaternion deltaSubRot = Quaternion.Euler(subRb.angularVelocity * (Mathf.Rad2Deg * dt));
        Quaternion nextSubRot = deltaSubRot * currentSubRot;

        // 2. Isole la vitesse locale du joueur dans le repère physique actuel du sous-marin
        Vector3 subPointVel = subRb.GetPointVelocity(_rb.position);
        Vector3 worldRelVel = _rb.linearVelocity - subPointVel;
        _localVelocity = Quaternion.Inverse(currentSubRot) * worldRelVel;


        // 3. Applique le déplacement et le freinage en local
        ApplyLocalMovement(boardedSubmarine.GetSubTransform());
        ApplyLocalDragAndSpeedControl();

        // 4. Compensation exacte de l'arc de cercle (position future du point sous les pieds du joueur)
        Vector3 localOffsetFromSub = Quaternion.Inverse(currentSubRot) * (_rb.position - subRb.position);
        Vector3 currentSubPos = subRb.position + (currentSubRot * localOffsetFromSub);
        Vector3 nextSubPos = (subRb.position + subRb.linearVelocity * dt) + (nextSubRot * localOffsetFromSub);
        Vector3 exactSubArcVel = (nextSubPos - currentSubPos) / dt;

        // 5. Reconvertit la vitesse locale avec la rotation finale (nextSubRot)
        _rb.linearVelocity = exactSubArcVel + (nextSubRot * _localVelocity);

        // 6. Rotation exacte mesurée sur l'angle réel du sous-marin (remplace angularVelocity * dt)
        float currentSubYaw = nextSubRot.eulerAngles.y;
        if (!_hasLastSubYaw)
        {
            _lastSubYaw = currentSubYaw;
            _hasLastSubYaw = true;
        }

        float yawDelta = Mathf.DeltaAngle(_lastSubYaw, currentSubYaw);
        _lastSubYaw = currentSubYaw;
        _cameraController.AddExternalYaw(yawDelta);
    }
    else
    {
        _hasLastSubYaw = false;
        MovePlayer();
        SpeedControl();
        MovementStateHandler();
    }
}
    
    private void ApplyLocalMovement(Transform subTransform)
{
    // On désactive le damping global de Unity (on gère le freinage en local juste après)
    _rb.linearDamping = 0f;
    _rb.useGravity = !OnSlope();

    _moveSpeed = _isSprinting ? runspeed : walkspeed;

    // Convertit la direction de marche (orientation.forward / right) dans le repère local du sous-marin
    Vector3 worldMoveDir = orientation.forward * _moveInput.y + orientation.right * _moveInput.x;
    Vector3 localMoveDir = subTransform.InverseTransformDirection(worldMoveDir).normalized;

    if (OnSlope())
    {
        Vector3 localSlopeNormal = subTransform.InverseTransformDirection(slopeHit.normal);
        Vector3 slopeMoveDir = Vector3.ProjectOnPlane(localMoveDir, localSlopeNormal).normalized;
        _localVelocity += slopeMoveDir * (_moveSpeed * 20f * Time.fixedDeltaTime);

        if (_localVelocity.y > 0f && !_isExitingSlope)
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
    // 1. Freinage horizontal (X et Z locaux uniquement, jamais sur Y pour ne pas freiner le saut/chute)
    if (_isGrounded)
    {
        Vector2 flatLocalVel = new Vector2(_localVelocity.x, _localVelocity.z);
        flatLocalVel = Vector2.Lerp(flatLocalVel, Vector2.zero, groundDrag * Time.fixedDeltaTime);

        if(_moveInput.sqrMagnitude < 0.01f && flatLocalVel.sqrMagnitude < 0.0025f) 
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
            
        }else if (_isGrounded && _isSprinting && !_isSwimming)
        {
            movementState = MovementState.sprinting;
            _rb.linearDamping = groundDrag;
            _moveSpeed = runspeed;
            _rb.useGravity = !OnSlope();

        }
        else if(!_isGrounded && !_isSwimming)
        {
            movementState = MovementState.air;
            _rb.linearDamping = 0;
            _rb.useGravity = !OnSlope();


        }else if (_isSwimming)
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
            Vector3 dampedRelXZ = Vector3.Lerp(new Vector3(relVel.x, 0f, relVel.z), Vector3.zero, groundDrag * Time.fixedDeltaTime);
            _rb.linearVelocity = new Vector3(subVel.x + dampedRelXZ.x, _rb.linearVelocity.y, subVel.z + dampedRelXZ.z);
        }
        
        if (_isSwimming)
        {
            Vector3 swimDirection = cameraTransform.forward * _moveInput.y + cameraTransform.right * _moveInput.x;
            _rb.AddForce(swimDirection.normalized * (_moveSpeed * 20f),ForceMode.Force);
            
            float verticalDir = 0f;
            if (_isSwimmingUp) verticalDir += 1f;
            if (_isSwimmingDown) verticalDir -= 1f;

            _rb.AddForce(Vector3.up * (verticalDir * _moveSpeed * 20f), ForceMode.Force);
            return;
        }
        
        //not swimming
        movedirection = orientation.forward * _moveInput.y + orientation.right * _moveInput.x;
        
        if (OnSlope())
        {
            _rb.AddForce(Vector3.ProjectOnPlane(movedirection, slopeHit.normal).normalized * (_moveSpeed * 20f), ForceMode.Force);
            if (_rb.linearVelocity.y > 0)
            {
                _rb.AddForce(Vector3.down * 80f, ForceMode.Force);
            }
        }
        
        if (_isGrounded)
        {
            _rb.AddForce(movedirection.normalized * (_moveSpeed * 10f),ForceMode.Force);
        }else if (!_isGrounded)
        {
            _rb.AddForce(movedirection.normalized * (_moveSpeed * 10f * airMultiplier),ForceMode.Force);
        }
    }
    

    private void SpeedControl()
    {
        
        Vector3 subVel = (boardedSubmarine != null && !_isSwimming) ? boardedSubmarine.GetCurrentVelocity() : Vector3.zero;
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
                _rb.linearVelocity = new Vector3(subVel.x + limitedFlat.x, _rb.linearVelocity.y, subVel.z + limitedFlat.z);
            }
        }
    }

    public void OnJump(InputAction.CallbackContext context)
    {

        if (_isSwimming)
        {
            if (context.performed) _isSwimmingUp = true;
            else if (context.canceled) _isSwimmingUp = false;
            
        }else if(context.performed && _isGrounded && _readyToJump )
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
            Transform subTransform = boardedSubmarine.GetSubTransform();
            Rigidbody subRb = boardedSubmarine.GetSubRigidbody();

            Vector3 subPointVel = subRb.GetPointVelocity(_rb.position);
            Vector3 localVel = subTransform.InverseTransformDirection(_rb.linearVelocity - subPointVel);
            localVel.y = (jumpForce*0.75f) + (Physics.gravity.y * Time.fixedDeltaTime);
            _rb.linearVelocity = subPointVel + subTransform.TransformDirection(localVel);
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
        if (context.performed)
        {
            _isSprinting = true;
        }
        else if (context.canceled)
        {
            _isSprinting = false;
        }
    }

    public bool OnSlope()
    {
        
        if (Physics.Raycast(_rb.position, Vector3.down, out slopeHit, playerHeight * 0.5f + 0.3f))
        {
            float angle = Vector3.Angle(Vector3.up, slopeHit.normal);
            return angle < maxSlopeAngle && angle != 0;
        }

        return false;
    }
    
    
    public void OnCrouch(InputAction.CallbackContext context)
    {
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
            transform.SetPositionAndRotation(destination.position, destination.rotation);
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
            Rigidbody subRb = submarine.GetSubRigidbody();

            // 1. Place le joueur sur le siège
            transform.position = helmPos.position;
            _rb.position = helmPos.position;
            _rb.linearVelocity = subRb.GetPointVelocity(helmPos.position);
            _rb.angularVelocity = Vector3.zero;

            // 2. Calcule la position exacte des yeux à partir de localPosition.y de cameraHeadPos
            Vector3 futureEyePos = helmPos.position + Vector3.up * cameraHeadPos.localPosition.y;
            Vector3 lookDir = (submarine.GetScreenTransform().position - futureEyePos).normalized;

            // 3. Calcule le Yaw (horizontal) et le Pitch (vertical X) proprement
            float targetYaw = Mathf.Atan2(lookDir.x, lookDir.z) * Mathf.Rad2Deg;
            float horizontalDist = new Vector2(lookDir.x, lookDir.z).magnitude;
            float targetPitch = -Mathf.Atan2(lookDir.y, horizontalDist) * Mathf.Rad2Deg;

            // 3. Oriente uniquement la caméra et les visuels (pas le Rigidbody)
            _cameraController.SetLookAngles(targetPitch, targetYaw);

            // Mémorise l'écart d'angle exact entre le joueur et le sous-marin
            _pilotingLocalYawOffset = Mathf.DeltaAngle(subRb.rotation.eulerAngles.y, targetYaw);

            Physics.SyncTransforms();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }else
        {
            _cameraController.SyncRotationWithCurrentTransform();
            
            // Reverrouiller la souris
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
        boardedSubmarine = sub;
        _hasLastSubYaw = false;
    }
   
}