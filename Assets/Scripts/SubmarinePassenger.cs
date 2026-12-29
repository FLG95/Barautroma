using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class SubmarinePassenger : MonoBehaviour
{
    [Header("Configuration")]
    [SerializeField] private SubmarineNavigation boardedSubmarine;
    [Tooltip("Seuil de dérive (en mètres) avant resynchronisation contre un mur/plancher")]
    [SerializeField] private float driftThreshold = 0.05f;

    public SubmarineNavigation BoardedSubmarine => boardedSubmarine;
    public bool IsBoarded => boardedSubmarine != null;

    // Vitesse locale dans le repère du sous-marin (X, Y, Z).
    // Modifiée par NewPlayerMovement ou EnemyFollowAI.
    public Vector3 LocalVelocity { get; set; }

    private Rigidbody _rb;
    private Vector3 _localSubPos;
    private bool _hasLocalSubPos;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
    }

    public void SetBoardedSubmarine(SubmarineNavigation sub)
    {
        // En sortant du sous-marin, on convertit la vitesse locale en vitesse monde
        if (boardedSubmarine != null && sub == null && _rb != null)
        {
            _rb.linearVelocity = boardedSubmarine.GetSubTransform().TransformDirection(LocalVelocity);
        }

        boardedSubmarine = sub;
        _hasLocalSubPos = false;
    }

    // Appelle cette méthode dans FixedUpdate depuis le script du joueur ou de l'ennemi
    // APRES avoir mis à jour LocalVelocity.
    public void ApplySubmarinePhysics(bool allowFreeYResync)
    {
        if (boardedSubmarine == null)
        {
            _hasLocalSubPos = false;
            return;
        }

        Rigidbody subRb = boardedSubmarine.GetSubRigidbody();
        float dt = Time.fixedDeltaTime;

        // 1. Vitesses exactes prédites à la fin du pas physique
        Vector3 predictedSubVel = boardedSubmarine.GetPredictedLinearVelocity(dt);
        Vector3 predictedSubAngVel = boardedSubmarine.GetPredictedAngularVelocity(dt);

        // 2. Rotation exacte autour de l'axe instantané et du worldCenterOfMass
        Quaternion currentSubRot = subRb.rotation;
        float angleDeg = predictedSubAngVel.magnitude * Mathf.Rad2Deg * dt;
        Quaternion deltaRot = angleDeg > 1e-6f
            ? Quaternion.AngleAxis(angleDeg, predictedSubAngVel.normalized)
            : Quaternion.identity;
        Quaternion nextSubRot = deltaRot * currentSubRot;

        Vector3 currentCenterOfMass = subRb.worldCenterOfMass;
        Vector3 nextCenterOfMass = currentCenterOfMass + predictedSubVel * dt;

        // 3. Position locale réelle actuelle dans le repère du sous-marin
        Vector3 actualLocalPos = Quaternion.Inverse(currentSubRot) * (_rb.position - currentCenterOfMass);

        if (!_hasLocalSubPos)
        {
            _localSubPos = actualLocalPos;
            _hasLocalSubPos = true;
        }
        else
        {
            Vector3 drift = actualLocalPos - _localSubPos;

            // Resynchronise Y librement si au sol ou bloqué verticalement en nage
            if (allowFreeYResync || Mathf.Abs(drift.y) > driftThreshold)
            {
                _localSubPos.y = actualLocalPos.y;
            }

            // Resynchronise X et Z lors d'un vrai choc/mur
            float horizDriftSqr = drift.x * drift.x + drift.z * drift.z;
            if (horizDriftSqr > driftThreshold * driftThreshold)
            {
                _localSubPos.x = actualLocalPos.x;
                _localSubPos.z = actualLocalPos.z;
            }
        }

        // 4. Intégration de la vitesse locale et conversion en vitesse monde exacte
        _localSubPos += LocalVelocity * dt;
        Vector3 targetWorldPos = nextCenterOfMass + (nextSubRot * _localSubPos);
        _rb.linearVelocity = (targetWorldPos - _rb.position) / dt;
    }

    // Réinitialise le suivi de position locale (utile lors du pilotage ou d'une téléportation / échelle).
    public void ResetLocalTracking()
    {
        _hasLocalSubPos = false;
        LocalVelocity = Vector3.zero;
    }

    // Convertit une direction monde en direction locale du sous-marin.
    public Vector3 InverseTransformDirection(Vector3 worldDir)
    {
        return boardedSubmarine != null
            ? boardedSubmarine.GetSubTransform().InverseTransformDirection(worldDir)
            : worldDir;
    }
}