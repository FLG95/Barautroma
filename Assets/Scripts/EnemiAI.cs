using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class EnemyFollowAI : MonoBehaviour
{
    [Header("Cibles")]
    public Transform player;
    public Transform submarine;

    [Header("Paramètres de détection")]
    public float sightRange = 15f;
    [Range(0f, 360f)]
    public float fieldOfView = 120f;
    public LayerMask obstacleMask;

    [Header("Paramètres de mouvement (Rigidbody)")]
    public float moveSpeed = 4f;
    public float rotationSpeed = 5f;
    public float stoppingDistance = 2.5f;
    public bool allow3DMovement = true;

    private Rigidbody rb;
    private Transform currentTarget;

    void Start()
    {
        rb = GetComponent<Rigidbody>();

        // Force l'interpolation pour supprimer les saccades visuelles
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        if (submarine == null)
        {
            GameObject s = GameObject.FindGameObjectWithTag("Submarine");
            if (s != null) submarine = s.transform;
        }
    }

    void Update()
    {
        FindVisibleTarget();
    }

    void FixedUpdate()
    {
        if (currentTarget != null)
        {
            FollowTarget(currentTarget);
        }
        else
        {
            // Arrêt en douceur si plus de cible
            rb.velocity = Vector3.Lerp(rb.velocity, Vector3.zero, Time.fixedDeltaTime * 3f);
            // Sur Unity 6 : rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, Vector3.zero, Time.fixedDeltaTime * 3f);
        }
    }

    void FindVisibleTarget()
    {
        bool canSeePlayer = CanSeeTarget(player);
        bool canSeeSub = CanSeeTarget(submarine);

        if (canSeePlayer && canSeeSub)
        {
            float distToPlayer = Vector3.Distance(rb.position, player.position);
            float distToSub = Vector3.Distance(rb.position, submarine.position);
            currentTarget = (distToPlayer <= distToSub) ? player : submarine;
        }
        else if (canSeePlayer)
        {
            currentTarget = player;
        }
        else if (canSeeSub)
        {
            currentTarget = submarine;
        }
        else
        {
            currentTarget = null;
        }
    }

    bool CanSeeTarget(Transform target)
    {
        if (target == null) return false;

        Vector3 directionToTarget = (target.position - rb.position).normalized;
        float distanceToTarget = Vector3.Distance(rb.position, target.position);

        if (distanceToTarget > sightRange)
            return false;

        float angleToTarget = Vector3.Angle(transform.forward, directionToTarget);
        if (angleToTarget > fieldOfView * 0.5f)
            return false;

        if (Physics.Raycast(rb.position, directionToTarget, distanceToTarget, obstacleMask))
            return false;

        return true;
    }

    void FollowTarget(Transform target)
    {
        Vector3 direction = target.position - rb.position;
        float distance = direction.magnitude;

        if (!allow3DMovement)
        {
            direction.y = 0;
        }

        if (direction.sqrMagnitude > 0.001f)
        {
            direction.Normalize();

            // 1. Rotation fluide
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            Quaternion nextRotation = Quaternion.Slerp(rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(nextRotation);
        }

        // 2. Déplacement par vélocité (beaucoup plus fluide que MovePosition)
        if (distance > stoppingDistance)
        {
            Vector3 desiredVelocity = direction * moveSpeed;

            // Si l'ennemi est au sol avec gravité, on préserve la gravité (Y)
            if (!allow3DMovement && rb.useGravity)
            {
                desiredVelocity.y = rb.velocity.y;
                // Sur Unity 6 : desiredVelocity.y = rb.linearVelocity.y;
            }

            rb.velocity = Vector3.Lerp(rb.velocity, desiredVelocity, Time.fixedDeltaTime * 5f);
            // Sur Unity 6 : rb.linearVelocity = ...
        }
        else
        {
            // Arrêt en douceur une fois arrivé à distance d'arrêt
            Vector3 stopVel = (!allow3DMovement && rb.useGravity) ? new Vector3(0, rb.velocity.y, 0) : Vector3.zero;
            rb.velocity = Vector3.Lerp(rb.velocity, stopVel, Time.fixedDeltaTime * 5f);
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);

        Vector3 leftBoundary = Quaternion.Euler(0, -fieldOfView * 0.5f, 0) * transform.forward * sightRange;
        Vector3 rightBoundary = Quaternion.Euler(0, fieldOfView * 0.5f, 0) * transform.forward * sightRange;

        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.position, transform.position + leftBoundary);
        Gizmos.DrawLine(transform.position, transform.position + rightBoundary);

        if (currentTarget != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(transform.position, currentTarget.position);
        }
    }
}