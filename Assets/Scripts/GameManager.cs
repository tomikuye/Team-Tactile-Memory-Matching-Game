using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class GameManager : MonoBehaviour
{
    [Header("Game Objects")]
    [SerializeField] private Card cardPrefab;
    [SerializeField] private Transform gameArea;
    [SerializeField] private Sprite[] sprites;
    [SerializeField] private Sprite hiddenSprite;
    [SerializeField] private GameObject playButton;

    [Header("UI")]
    [SerializeField] private TMP_Text matchesText;
    [SerializeField] private TMP_Text attemptsText;
    [SerializeField] private TMP_Text goodJobText;
    [SerializeField] private TMP_Text winText;
    [SerializeField] private TMP_Text statusText;

    [Header("References")]
    [SerializeField] private HighScore highScore;

    private List<Card> allCards       = new List<Card>();
    private Dictionary<int, Card> cardById = new Dictionary<int, Card>();

    private Card firstSelected;
    private Card secondSelected;
    private int  firstSelectedLogicalId  = -1;
    private int  secondSelectedLogicalId = -1;

    private bool isChecking = false;

    private int matches    = 0;
    private int attempts   = 0;
    private int totalPairs = 0;
    private int numTiles   = 0;

    private Coroutine menuCoroutine;

    enum GameMode
    {
        None,
        Menu,
        Playing
    }
    private GameMode gameMode = GameMode.None;

    void Start()
    {
        if (statusText != null)
            statusText.text = "Connecting to tiles...";

        if (playButton != null)
            playButton.SetActive(false);
    }

    public void SpawnFromLayout(Dictionary<int, (Vector2Int pos, int physicalId, int keyIndex, TileTopType tileTopType)> positions)
    {
        if (positions.Count % 2 != 0)
        {
            Debug.LogError($"[GameManager] Odd number of logical tiles ({positions.Count}). " +
                           "Card matching requires an even number.");
            return;
        }

        totalPairs = positions.Count / 2;
        numTiles   = positions.Count;

        if (totalPairs > sprites.Length)
        {
            Debug.LogError($"[GameManager] Not enough sprites ({sprites.Length}) for {totalPairs} pairs.");
            return;
        }

        int minX = int.MaxValue, minY = int.MaxValue;
        int maxX = int.MinValue, maxY = int.MinValue;
        int maxLogicalId = 0;

        foreach (KeyValuePair<int, (Vector2Int pos, int physicalId, int keyIndex, TileTopType tileTopType)> entry in positions)
        {
            Vector2Int p  = entry.Value.pos;
            int logicalId = entry.Key;
            if (p.x < minX) minX = p.x;
            if (p.y < minY) minY = p.y;
            if (p.x > maxX) maxX = p.x;
            if (p.y > maxY) maxY = p.y;
            if (logicalId > maxLogicalId) maxLogicalId = logicalId;
        }

        // Build shuffled pair indices
        List<int> pairIndices = new List<int>();
        for (int p = 0; p < totalPairs; p++) { pairIndices.Add(p); pairIndices.Add(p); }
        for (int j = pairIndices.Count - 1; j > 0; j--)
        {
            int r = Random.Range(0, j + 1);
            int tmp = pairIndices[j]; pairIndices[j] = pairIndices[r]; pairIndices[r] = tmp;
        }

        // Shuffle logical ID order so pairs don't spawn adjacent
        List<int> logicalIdList = new List<int>(positions.Keys);
        for (int j = logicalIdList.Count - 1; j > 0; j--)
        {
            int r = Random.Range(0, j + 1);
            int tmp = logicalIdList[j]; logicalIdList[j] = logicalIdList[r]; logicalIdList[r] = tmp;
        }

        allCards.Clear();
        cardById.Clear();

        int i = 0;
        foreach (int logicalId in logicalIdList)
        {
            var (grid, physicalId, keyIndex, tileTopType) = positions[logicalId];

            float x = grid.x - (maxX + minX) / 2f;
            float y = grid.y - (maxY + minY) / 2f;

            int    pairIndex = pairIndices[i];
            Color  tileColor = Color.HSVToRGB((float)pairIndex / totalPairs, 0.8f, 0.9f);
            Sprite icon      = sprites[pairIndex];

            Card card = Instantiate(cardPrefab, gameArea);
            card.Init(this, logicalId, physicalId, keyIndex, tileTopType, tileColor, icon, hiddenSprite);
            card.transform.localPosition = new Vector3(x, y, 0f);

            allCards.Add(card);
            cardById[logicalId] = card;
            i++;
        }

        int numRows = (maxY - minY) + 1;
        int numCols = (maxX - minX) + 1;
        float scale = 6f / Mathf.Max(numRows, numCols);
        gameArea.localScale = Vector3.one * scale;

        if (statusText != null) statusText.text = "";
        if (playButton  != null) playButton.SetActive(true);

        gameMode      = GameMode.Menu;
       // menuCoroutine = StartCoroutine(MenuAnimation());

        UpdateHUD();
    }

    // Looping bob animation — cards gently bounce until Play is pressed
    private IEnumerator MenuAnimation()
    {
        float elapsed = 0f;
        while (gameMode == GameMode.Menu)
        {
            elapsed += Time.deltaTime;
            for (int i = 0; i < allCards.Count; i++)
            {
                float offset = Mathf.Sin(elapsed * 2f + i * 0.8f) * 0.1f;
                Vector3 basePos = allCards[i].transform.localPosition;
                allCards[i].transform.localPosition = new Vector3(basePos.x, basePos.y + offset * Time.deltaTime * 10f, basePos.z);
            }
            yield return null;
        }

        // Reset card positions when animation stops
        foreach (Card card in allCards)
        {
            Vector3 p = card.transform.localPosition;
            card.transform.localPosition = new Vector3(p.x, Mathf.Round(p.y * 10f) / 10f, p.z);
        }
    }

    public void Play()
    {

        playButton.SetActive(false);

        // Reset all cards face down and reshuffle pairs
        foreach (Card card in allCards)
            card.ResetCard();

        // Reshuffle pairs on each new game
        List<int> pairIndices = new List<int>();
        for (int p = 0; p < totalPairs; p++) { pairIndices.Add(p); pairIndices.Add(p); }
        for (int j = pairIndices.Count - 1; j > 0; j--)
        {
            int r = Random.Range(0, j + 1);
            int tmp = pairIndices[j]; pairIndices[j] = pairIndices[r]; pairIndices[r] = tmp;
        }

        int idx = 0;
        foreach (Card card in allCards)
        {
            int    pairIndex = pairIndices[idx];
            Color  tileColor = Color.HSVToRGB((float)pairIndex / totalPairs, 0.8f, 0.9f);
            Sprite icon      = sprites[pairIndex];
            card.UpdatePair(tileColor, icon);
            idx++;
        }

        matches    = 0;
        attempts   = 0;
        firstSelected           = null;
        secondSelected          = null;
        firstSelectedLogicalId  = -1;
        secondSelectedLogicalId = -1;
        isChecking              = false;

        gameMode = GameMode.Playing;
        UpdateHUD();
    }

    public void OnTilePressed(int logicalId)
    {
        if (gameMode != GameMode.Playing) return;
        if (isChecking) return;
        if (!cardById.ContainsKey(logicalId)) return;

        Card card = cardById[logicalId];
        if (card.isMatched || card.isSelected) return;

        card.Show();

        if (firstSelected == null)
        {
            firstSelected          = card;
            firstSelectedLogicalId = logicalId;
        }
        else
        {
            secondSelected          = card;
            secondSelectedLogicalId = logicalId;
            attempts++;
            UpdateHUD();
            StartCoroutine(CheckMatch());
        }
    }

    private IEnumerator CheckMatch()
    {
        isChecking = true;

        if (firstSelected.tileColor == secondSelected.tileColor)
        {
            matches++;
            UpdateHUD();

            firstSelected.SetMatched();
            secondSelected.SetMatched();

            if (matches == totalPairs)
            {
                StartCoroutine(WinSequence());
                yield break;
            }

            StartCoroutine(ShowGoodJob());
        }
        else
        {
            yield return StartCoroutine(firstSelected.FlashMismatch());
            yield return StartCoroutine(secondSelected.FlashMismatch());
        }

        firstSelected           = null;
        secondSelected          = null;
        firstSelectedLogicalId  = -1;
        secondSelectedLogicalId = -1;
        isChecking              = false;
    }

    private IEnumerator WinSequence()
    {
        // Save high score
        bool isNewHighScore = false;
        int mismatches = attempts - matches;
        int score      = matches * 100 - mismatches * 25;

        if (highScore != null)
            isNewHighScore = highScore.CheckAndSaveScore(totalPairs, attempts);

        // All matched tiles stay lit — show win text
        if (winText != null)
        {
            winText.gameObject.SetActive(true);
            yield return new WaitForSeconds(3f);
            winText.gameObject.SetActive(false);
        }

        // Return to menu
        gameMode      = GameMode.Menu;
        if (playButton != null) playButton.SetActive(true);
    }

    private IEnumerator ShowGoodJob()
    {
        if (goodJobText != null)
        {
            goodJobText.gameObject.SetActive(true);
            yield return new WaitForSeconds(1.5f);
            goodJobText.gameObject.SetActive(false);
        }
    }

    private void UpdateHUD()
    {
        if (matchesText  != null) matchesText.text  = "Matches: "  + matches;
        if (attemptsText != null) attemptsText.text = "Attempts: " + attempts;
    }
}