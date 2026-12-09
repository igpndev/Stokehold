using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class CardView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private float hoverScale = 1.15f;
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color hoverColor = new Color(1f, 0.9f, 0.4f, 1f);

    private Image cardImage;
    private Vector3 defaultScale;

    private void Awake()
    {
        cardImage = GetComponent<Image>();
        defaultScale = transform.localScale;

        if (cardImage != null)
        {
            cardImage.color = normalColor;
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        transform.localScale = defaultScale * hoverScale;
        if (cardImage != null)
        {
            cardImage.color = hoverColor;
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        transform.localScale = defaultScale;
        if (cardImage != null)
        {
            cardImage.color = normalColor;
        }
    }
}