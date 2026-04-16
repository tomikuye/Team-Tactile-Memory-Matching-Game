using UnityEngine;
using TMPro;

/// <summary>
/// Tracks the high score (fewest attempts) for the current pair count.
/// Displays it in the menu and shows when you beat it.
/// Saves to PlayerPrefs so it persists between sessions.
/// </summary>
public class HighScore : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TMP_Text highScoreText;

    private int currentPairCount = 0;

    public void UpdateDisplay(int pairCount)
    {
        currentPairCount = pairCount;
        int highScore = GetHighScore(pairCount);

        if (highScore > 0)
        {
            highScoreText.text = "High Score: " + highScore + " attempts";
        }
        else
        {
            highScoreText.text = "High Score: ---";
        }
    }

    // Returns true if this is a new high score
    public bool CheckAndSaveScore(int pairCount, int attempts)
    {
        int currentHighScore = GetHighScore(pairCount);

        if (currentHighScore == 0 || attempts < currentHighScore)
        {
            PlayerPrefs.SetInt("HighScore_" + pairCount, attempts);
            PlayerPrefs.Save();
            return true;
        }

        return false;
    }

    public int GetHighScore(int pairCount)
    {
        return PlayerPrefs.GetInt("HighScore_" + pairCount, 0);
    }

    // Optional: Clear all high scores for testing
    public void ClearAllHighScores()
    {
        for (int pairs = 2; pairs <= 8; pairs++)
        {
            PlayerPrefs.DeleteKey("HighScore_" + pairs);
        }
        PlayerPrefs.Save();
        UpdateDisplay(currentPairCount);
    }
}