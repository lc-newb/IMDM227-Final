using UnityEngine;
using UnityEngine.AI;

public class EnemyBehavior : MonoBehaviour
{
    public float distance;
    public Transform player;
    public NavMeshAgent navMeshAgent;

    public int attackDmg = 10;
    public float cooldown = 2.0f;
    private float nextAttackTime = 0f;
    private bool isAlive = true;

    private PlayerHealth playerHealth;

    void Start()
    {
        if (player != null)
        {
            playerHealth = player.GetComponent<PlayerHealth>();
        }
    }

    void Update()
    {
        distance = Vector3.Distance(this.transform.position, player.position);

        if (distance < 10)
        {
            navMeshAgent.destination = player.position;
        }
    }

    void OnTriggerStay(Collider collision)
    {
        if (collision.gameObject.CompareTag("Player") && Time.time >= nextAttackTime && isAlive)
        {
            EnemyAttack(collision.gameObject);
            nextAttackTime = Time.time + cooldown;
        }
    }

    void EnemyAttack(GameObject playerObject)
    {
        if (playerHealth != null)
        {
            playerHealth.currHealth -= attackDmg;
            
            if(playerHealth.currHealth <= 0)
            {
                isAlive = false;
                playerHealth.currHealth = 0;
                playerObject.SetActive(false);
                Debug.Log("Player is dead.");
            }
            else
            {
                Debug.Log("Player health is now: " + playerHealth.currHealth);
            }
        }
    }
}
