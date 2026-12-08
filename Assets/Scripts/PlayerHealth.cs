using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    public int maxHealth = 100;
    public int currHealth;
    
    void Start()
    {
        currHealth = maxHealth;
    }
}
