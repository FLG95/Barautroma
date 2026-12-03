using System;
using System.ComponentModel;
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
    [SerializeField]
    private Rigidbody subRb;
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
    
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;

    }

    private void Update()
    {
        _isGrounded = Physics.Raycast(transform.position, Vector3.down, playerHeight * 0.5f+ 0.2f, groundLayerMask);

    }

    private void FixedUpdate()
    {
        MovePlayer();
        SpeedControl();
        MovementStateHandler();
        //Debug.Log(_rb.linearVelocity.magnitude);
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

    public void MoveSubmarine(Submarine submarine)
    {
        if (_isInteracting)
        {
            Debug.Log("bouge");
            submarine.Move();
        }
    }

    public void OnInterract(InputAction.CallbackContext context)
    {
        _isInteracting = context.performed;
    }
   
}
