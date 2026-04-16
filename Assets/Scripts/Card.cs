using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class Card : MonoBehaviour
{
    private GameManager gameManager;
    private SpriteRenderer spriteRenderer;

    [SerializeField] private SpriteRenderer crestRenderer;
    [SerializeField] private Sprite backgroundSprite;

    public Sprite hiddenIconSprite;
    public Sprite iconSprite;

    public bool isSelected;
    public bool isMatched;

    public Color tileColor;

    private int          logicalTileID;
    private int          physicalTileID;
    private int          keyIndex;
    private TileTopType  tileTopType;

    private float lastPressTime = 0f;
    private float pressCooldown = 0.5f;

    [SerializeField] private InputActionReference clickAction;

    public void Init(GameManager gameManager, int logicalTileID, int physicalTileID, int keyIndex, TileTopType tileTopType, Color tileColor, Sprite icon, Sprite hidden)
    {
        this.gameManager    = gameManager;
        this.logicalTileID  = logicalTileID;
        this.physicalTileID = physicalTileID;
        this.keyIndex       = keyIndex;
        this.tileTopType    = tileTopType;
        this.tileColor      = tileColor;
        this.iconSprite     = icon;
        this.hiddenIconSprite = hidden;

        spriteRenderer = GetComponent<SpriteRenderer>();

        if (hiddenIconSprite != null)
        {
            float targetSize = 0.8f;
            float spriteSize = hiddenIconSprite.bounds.size.x;
            transform.localScale = Vector3.one * (targetSize / spriteSize);
        }

        Debug.Log($"[Card] Init logical={logicalTileID} physical={physicalTileID} key={keyIndex} type={tileTopType}");

        // On startup send black to all 9 keys if LBUTTS, otherwise just key 0
        if (tileTopType == TileTopType.LBUTTS)
        {
            for (int k = 0; k < 9; k++)
                SendColor(0, 0, 0, k);
        }

        Hide();
    }

    // Called by GameManager on Play() to reassign pair without reinitializing
    public void UpdatePair(Color newColor, Sprite newIcon)
    {
        tileColor  = newColor;
        iconSprite = newIcon;
        Hide();
    }

    private void OnEnable()
    {
        if (clickAction != null)
        {
            clickAction.action.Enable();
            clickAction.action.performed += OnInputTriggered;
        }
        UDPServer.OnTileSystemReceived += OnTileSystemReceived;
    }

    private void OnDisable()
    {
        if (clickAction != null)
        {
            clickAction.action.performed -= OnInputTriggered;
            clickAction.action.Disable();
        }
        UDPServer.OnTileSystemReceived -= OnTileSystemReceived;
    }

    private void OnInputTriggered(InputAction.CallbackContext context)
    {
        Vector2 mousePos = Mouse.current.position.ReadValue();
        Ray ray = Camera.main.ScreenPointToRay(mousePos);
        RaycastHit2D hit = Physics2D.GetRayIntersection(ray);

        if (hit.collider != null && hit.collider.gameObject == gameObject)
            OnCardClick();
    }

    private void OnTileSystemReceived(TileSystem system)
    {
        TileState state = system.Tiles[physicalTileID - 1];

        if (state.Tiletop.Value[keyIndex] == 1)
        {
            if (Time.time - lastPressTime > pressCooldown)
            {
                lastPressTime = Time.time;
                OnCardClick();
            }
        }
    }

    public void OnCardClick()
    {
        if (isMatched || isSelected || gameManager == null) return;
        gameManager.OnTilePressed(logicalTileID);
    }

    public void Show()
    {
        spriteRenderer.sprite = backgroundSprite;
        spriteRenderer.color  = new Color(tileColor.r, tileColor.g, tileColor.b, 1f);

        if (crestRenderer != null && iconSprite != null)
        {
            crestRenderer.sprite = iconSprite;
            crestRenderer.color  = Color.white;
            float crestTargetSize = 0.8f;
            float crestSpriteSize = iconSprite.bounds.size.x;
            crestRenderer.transform.localScale = Vector3.one * (crestTargetSize / crestSpriteSize);
        }

        isSelected = true;
        SendColor((byte)(tileColor.r * 255), (byte)(tileColor.g * 255), (byte)(tileColor.b * 255), keyIndex);
    }

    public void Hide()
    {
        spriteRenderer.sprite = hiddenIconSprite;
        spriteRenderer.color  = Color.white;

        if (crestRenderer != null)
            crestRenderer.color = Color.clear;

        isSelected = false;
        SendColor(0, 0, 0, keyIndex);
    }

    public void SetMatched()
    {
        isMatched = true;

        spriteRenderer.sprite = backgroundSprite;
        spriteRenderer.color  = new Color(tileColor.r, tileColor.g, tileColor.b, 1f);

        if (crestRenderer != null && iconSprite != null)
        {
            crestRenderer.sprite = iconSprite;
            crestRenderer.color  = Color.white;
            float crestTargetSize = 0.8f;
            float crestSpriteSize = iconSprite.bounds.size.x;
            crestRenderer.transform.localScale = Vector3.one * (crestTargetSize / crestSpriteSize);
        }

        SendColor((byte)(tileColor.r * 255), (byte)(tileColor.g * 255), (byte)(tileColor.b * 255), keyIndex);
    }

    public IEnumerator FlashMismatch()
    {
        spriteRenderer.sprite = backgroundSprite;
        spriteRenderer.color  = Color.red;

        if (crestRenderer != null)
            crestRenderer.color = Color.clear;

        SendColor(255, 0, 0, keyIndex);

        yield return new WaitForSeconds(0.8f);

        Hide();
    }

    public void ResetCard()
    {
        isSelected = false;
        isMatched  = false;
        Hide();
    }

    public void SetIconSprite(Sprite sp) { iconSprite = sp; }

    // Shared helper so every command goes through one place
    private void SendColor(byte r, byte g, byte b, int key)
    {
        byte[] cmd =
        {
            (byte)physicalTileID,
            (byte)TileCommandType.SET_COLOR,
            4,
            r, g, b,
            (byte)key
        };
        UDPServer.SendData(cmd);
    }
}