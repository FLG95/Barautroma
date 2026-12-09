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

    private bool _isSprinting = false;
    private bool _isSwimming = false;

    private Vector3 movedirection;
    
    [Header("Submarine Piloting")]
    [SerializeField] private SubmarineNavigation activeSubmarine;
    [SerializeField] private SubmarineNavigation nearbySubmarine;
    [SerializeField] private LayerMask navScreenLayerMask;
    [SerializeField] private float maxRayDistance = 5f;
    
    private Vector2 _pointerScreenPos;

    [SerializeField] private bool _isPiloting = false;
    [SerializeField] private bool _isHoldingNavigate = false;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform cameraHeadPos;

    private CameraController _cameraController;
    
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
        _isGrounded = Physics.Raycast(transform.position, Vector3.down, playerHeight * 0.5f+ 0.2f, groundLayerMask);
        
        
        if (_isPiloting && _isHoldingNavigate && activeSubmarine != null && mainCamera != null)
        {


            // 2. Projette la souris à une distance fixe devant la caméra (ex. 5 unités)
            Vector3 screenPoint = new Vector3(_pointerScreenPos.x, _pointerScreenPos.y, maxRayDistance);
            Vector3 worldTarget = mainCamera.ScreenToWorldPoint(screenPoint);

            // 3. Crée un rayon qui part pile du centre de la caméra vers ce point
            Vector3 rayOrigin = mainCamera.transform.position;
            Vector3 rayDirection = (worldTarget - rayOrigin).normalized;
            Ray ray = new Ray(rayOrigin, rayDirection);

            
            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, navScreenLayerMask))
            {
                activeSubmarine.UpdateScreenInput(hit);
                
            }
        }
    }

    private void FixedUpdate()
    {
        MovePlayer();
        SpeedControl();
        MovementStateHandler();
    }
    
    
    public void OnMove(InputAction.CallbackContext context)
    {
        _moveInput = context.ReadValue<Vector2>();
        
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
        if (_isPiloting) return;
        
        if (_isSwimming)
        {
            Vector3 swimDirection = cameraTransform.forward * _moveInput.y + cameraTransform.right * _moveInput.x;
            _rb.AddForce(swimDirection.normalized * _moveSpeed * 20f,ForceMode.Force);
            
            float verticalDir = 0f;
            if (_isSwimmingUp) verticalDir += 1f;
            if (_isSwimmingDown) verticalDir -= 1f;

            _rb.AddForce(Vector3.up * verticalDir * _moveSpeed * 20f, ForceMode.Force);
            return;
        }
        
        //not swimming
        movedirection = orientation.forward * _moveInput.y + orientation.right * _moveInput.x;
        
        if (OnSlope())
        {
            _rb.AddForce(Vector3.ProjectOnPlane(movedirection, slopeHit.normal).normalized * _moveSpeed * 20f, ForceMode.Force);
            if (_rb.linearVelocity.y > 0)
            {
                _rb.AddForce(Vector3.down * 80f, ForceMode.Force);
            }
        }
        
        if (_isGrounded)
        {
            _rb.AddForce(movedirection.normalized * _moveSpeed * 10f,ForceMode.Force);
        }else if (!_isGrounded)
        {
            _rb.AddForce(movedirection.normalized * _moveSpeed * 10f * airMultiplier,ForceMode.Force);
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
        
        // On Slope
        if (OnSlope() && !_isExitingSlope)
        {
            if (_rb.linearVelocity.magnitude > _moveSpeed) 
                _rb.linearVelocity = _rb.linearVelocity.normalized * _moveSpeed;
            
        }
        // Not On Slope
        else
        {
            Vector3 flatVel = new Vector3(_rb.linearVelocity.x, 0, _rb.linearVelocity.z);
            if (flatVel.magnitude > _moveSpeed)
            {
                Vector3 limitedVel = flatVel.normalized * _moveSpeed;
                _rb.linearVelocity = new Vector3(limitedVel.x, _rb.linearVelocity.y, limitedVel.z);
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
        _rb.linearVelocity = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        _rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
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
        
        if (Physics.Raycast(transform.position, Vector3.down, out slopeHit, playerHeight * 0.5f + 0.3f))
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
        Debug.Log(_pointerScreenPos);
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
            // Stopper toute inertie et désactiver la physique dynamique du joueur
            _moveInput = Vector2.zero;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.isKinematic = true;
            
            // Téléporter exactement sur le point de pilotage (position)
            transform.position = submarine.GetPlayerPos().position;
            // Synchroniser immédiatement le moteur physique avec la nouvelle position
            Physics.SyncTransforms();
            
            // Look vers screen (rotation de la caméra)
            float eyeHeight = mainCamera.transform.position.y - transform.position.y;
            Vector3 futureEyePos = submarine.GetPlayerPos().position + Vector3.up * eyeHeight;
            Vector3 lookDir = submarine.GetScreenTransform().position - futureEyePos;
            mainCamera.transform.rotation = Quaternion.LookRotation(lookDir);

            // Déverrouiller la souris
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }else
        {
            
            // Réactiver la physique normale du joueur
            _rb.isKinematic = false;
            _rb.linearVelocity = Vector3.zero;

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
   
}
