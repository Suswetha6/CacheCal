using System.Collections.Generic;
using UnityEngine;
using TMPro; // ✅ IMPORTANT
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    [Header("Managers")]
    [SerializeField] private CalculationManager calculationManager;
    [SerializeField] private CacheManager cacheManager;

    [Header("UI")]
    [SerializeField] private TextMeshProUGUI targetText;
    [SerializeField] private TextMeshProUGUI selectedText;
    [SerializeField] private Card[] cards;   // Card1-4

    [Header("How To Play")]
    [SerializeField] private GameObject howToPlayPanel;

    [Header("End Panel")]
    [SerializeField] private GameObject endPanel;
    [SerializeField] private TextMeshProUGUI stepsText;
    [SerializeField] private TextMeshProUGUI scoreText;
    [SerializeField] private Button nextLevelButton;

    [Header("Buttons")]
    [SerializeField] private Button clearButton;

    // -------------------------------------------------------------------------

    [System.Serializable]
    private struct LevelData
    {
        public int target;
        public int[] cards;
        public int par;
    }

    private static readonly LevelData[] levels = new LevelData[]
    {
        new LevelData { target = 36, cards = new[] { 3, 6, 2, 5 }, par = 2 }, // easy:   multiple ×× paths
        new LevelData { target = 25, cards = new[] { 3, 4, 6, 7 }, par = 2 }, // medium: ×+ and ×− paths
        new LevelData { target = 40, cards = new[] { 3, 5, 7, 4 }, par = 2 }, // medium: single +× path
        new LevelData { target = 16, cards = new[] { 3, 4, 5, 7 }, par = 2 }, // hard:   addition chains
        new LevelData { target = 15, cards = new[] { 3, 9, 4, 7 }, par = 2 }, // hardest: single −× path
    };

    private int currentLevelIndex = 0;
    private bool bonusCacheNext = false;
    private bool isLoseState = false;
    private Card selectedCard1 = null;
    private Card selectedCard2 = null;

    // -------------------------------------------------------------------------

    void Start()
    {
        LoadLevel(currentLevelIndex);
        if (howToPlayPanel != null)
            howToPlayPanel.SetActive(true);
    }

    // Wire to the "Let's Play!" button inside HowToPlayPanel
    public void OnStartGame()
    {
        if (howToPlayPanel != null)
            howToPlayPanel.SetActive(false);
    }

    public void LoadLevel(int index)
    {
        currentLevelIndex = index;
        LevelData level = levels[index];

        calculationManager.ResetSteps();
        cacheManager.Clear();
        cacheManager.SetMaxSize(bonusCacheNext ? 3 : 2);
        bonusCacheNext = false;

        targetText.text = "Target: " + level.target;
        selectedText.text = "";

        for (int i = 0; i < cards.Length; i++)
        {
            cards[i].SetValue(level.cards[i]);
            cards[i].ResetCard();
        }

        selectedCard1 = null;
        selectedCard2 = null;
        endPanel.SetActive(false);
        UpdateClearButton();
    }

    // Called by Card.OnClick
    public void OnCardSelected(Card card)
    {
        if (selectedCard1 == null)
        {
            selectedCard1 = card;
            card.SetSelected(true);
            calculationManager.SelectNumber(card.GetValue());
            selectedText.text = card.GetValue().ToString();
        }
        else if (selectedCard2 == null && card != selectedCard1)
        {
            selectedCard2 = card;
            card.SetSelected(true);
            calculationManager.SelectNumber(card.GetValue());
            selectedText.text += " , " + card.GetValue();
        }
        UpdateClearButton();
    }

    public void OnOperatorPressed(string op)
    {
        Debug.Log($"[GM] Operator pressed: {op} | sel1={selectedCard1?.name} sel2={selectedCard2?.name}");
        int? result = calculationManager.Compute(op);
        Debug.Log($"[GM] Result: {(result.HasValue ? result.Value.ToString() : "null (invalid or incomplete selection)")}");

        if (result == null)
        {
            calculationManager.ClearSelection(); // sync if only 1 card was selected
            selectedCard1?.SetSelected(false);
            selectedCard2?.SetSelected(false);
            selectedCard1 = null;
            selectedCard2 = null;
            selectedText.text = "";
            UpdateClearButton();
            return;
        }

        // Cache cards are reusable — only consume original cards
        if (selectedCard1 != null && !selectedCard1.IsCache) selectedCard1.SetConsumed();
        else selectedCard1?.SetSelected(false);

        if (selectedCard2 != null && !selectedCard2.IsCache) selectedCard2.SetConsumed();
        else selectedCard2?.SetSelected(false);

        selectedCard1 = null;
        selectedCard2 = null;
        selectedText.text = "";
        UpdateClearButton();
        CheckWin(result.Value);
    }

    private void CheckWin(int latestResult)
    {
        LevelData level = levels[currentLevelIndex];

        bool won = latestResult == level.target;
        if (!won)
            foreach (int cached in cacheManager.GetValues())
                if (cached == level.target) { won = true; break; }

        if (won) { ShowEndPanel(); return; }

        if (!CanReachTarget())
        {
            Debug.Log("[GM] Lose: no path to target from current state.");
            ShowLosePanel();
        }
    }

    // 2-step lookahead: returns false only when target is unreachable in any 2-move sequence
    private bool CanReachTarget()
    {
        int target = levels[currentLevelIndex].target;
        var originals = new List<int>();
        foreach (Card c in cards)
            if (c.IsAvailable) originals.Add(c.GetValue());
        return SearchReachable(originals, cacheManager.GetValues(), target, 2);
    }

    private bool SearchReachable(List<int> orig, List<int> cache, int target, int depth)
    {
        if (orig.Contains(target) || cache.Contains(target)) return true;
        if (depth == 0 || orig.Count + cache.Count < 2) return false;

        int cacheMax = cacheManager.MaxSize;
        string[] ops = { "+", "-", "*", "/", "%" };

        var all = new List<int>(orig);
        all.AddRange(cache);
        var isOrig = new bool[all.Count];
        for (int k = 0; k < orig.Count; k++) isOrig[k] = true;

        for (int i = 0; i < all.Count; i++)
        for (int j = 0; j < all.Count; j++)
        {
            if (i == j) continue;
            foreach (string op in ops)
            {
                int? r = CalculationManager.TryCompute(all[i], all[j], op);
                if (r == null) continue;
                if (r == target) return true;

                var newOrig = new List<int>(orig);
                if (isOrig[i]) newOrig.Remove(all[i]);
                if (isOrig[j]) newOrig.Remove(all[j]);

                var newCache = new List<int>(cache);
                if (newCache.Count >= cacheMax) newCache.RemoveAt(0);
                newCache.Add(r.Value);

                if (SearchReachable(newOrig, newCache, target, depth - 1)) return true;
            }
        }
        return false;
    }

    private void ShowEndPanel()
    {
        isLoseState = false;
        var btnLabel = nextLevelButton.GetComponentInChildren<TextMeshProUGUI>();
        if (btnLabel != null) btnLabel.text = "Next Level";

        LevelData level = levels[currentLevelIndex];
        int steps = calculationManager.GetStepCount();

        string stars;
        if (steps <= level.par)
        {
            stars = "★★★ Perfect!";
            bonusCacheNext = true;
        }
        else if (steps == level.par + 1)
            stars = "★★ Good";
        else
            stars = "★ You can do better";

        List<string> stepList = calculationManager.GetSteps();
        stepsText.text = string.Join("\n", stepList);
        scoreText.text = stars;

        bool hasNext = currentLevelIndex + 1 < levels.Length;
        nextLevelButton.gameObject.SetActive(hasNext);

        endPanel.SetActive(true);
    }

    public void OnNextLevel()
    {
        if (isLoseState) { isLoseState = false; LoadLevel(currentLevelIndex); return; }
        LoadLevel(currentLevelIndex + 1);
    }

    public void OnRestart()
    {
        LoadLevel(currentLevelIndex);
    }

    private void ShowLosePanel()
    {
        isLoseState = true;
        stepsText.text = "No more moves!";
        scoreText.text = "Try again.";
        var btnLabel = nextLevelButton.GetComponentInChildren<TextMeshProUGUI>();
        if (btnLabel != null) btnLabel.text = "Retry";
        nextLevelButton.gameObject.SetActive(true);
        endPanel.SetActive(true);
    }

    // Greys out ClearButton when nothing is selected — makes its purpose obvious
    private void UpdateClearButton()
    {
        if (clearButton != null)
            clearButton.interactable = (selectedCard1 != null || selectedCard2 != null);
    }

    // Wire to ClearButton in Inspector — cancels the current card selection
    public void OnClearSelection()
    {
        Debug.Log($"[GM] Clear selection: deselecting {selectedCard1?.name}, {selectedCard2?.name}");
        calculationManager.ClearSelection();
        selectedCard1?.SetSelected(false);
        selectedCard2?.SetSelected(false);
        selectedCard1 = null;
        selectedCard2 = null;
        selectedText.text = "";
        UpdateClearButton();
    }
}