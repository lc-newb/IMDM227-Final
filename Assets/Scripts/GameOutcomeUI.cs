using TMPro;
using UnityEngine;

public class GameOutcomeUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI messageText; // WinLoseText
    [SerializeField] private GameObject blackPanel;       // full-screen black Image, optional
    [SerializeField] private GameObject deathCam; // starts disabled in the scene

    private bool ended;

    private void Start()
    {
        // Hidden until an outcome happens.
        messageText.gameObject.SetActive(false);
        if (blackPanel != null)
            blackPanel.SetActive(false);
    }
    

    public void ShowWin() => Show("You Win!", false);
    public void ShowLose() => Show("You died.", true);

    private void Show(string message, bool blackout)
    {
        Debug.Log("Show called: " + message);
        if (ended) return; // the first outcome wins, so you can't "win" after dying
        ended = true;
        messageText.text = message;
        messageText.gameObject.SetActive(true);
        if (blackPanel != null)
            blackPanel.SetActive(blackout);
        if (blackout && deathCam != null)
            deathCam.SetActive(true); // keeps a camera rendering after the player is deactivated
    }
}