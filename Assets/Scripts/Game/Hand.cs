using System.Collections.Generic;
using UnityEngine;

public class Hand : MonoBehaviour
{
    [SerializeField] private float smoothSpeed = 10f;
    private readonly List<Transform> cards = new List<Transform>();
    private Vector3 center;// центр ряда
    private float spacing; //расстояние между картами
    public int Count {get {return cards.Count;}}
    public void Setup(Vector3 handCenter,float cardSpacing)
    {
        center = handCenter;
        spacing = cardSpacing;
    }
    // новая карта встает в конец ряда.
    public void AddCard(Transform card)
    {
        if (card !=null && !cards.Contains(card))
            cards.Add(card);
    }
    // Убрать из руки (саму карту потом уничтожает вызывающий)
    public void RemoveCard(Transform card)
    {
        cards.Remove(card);
    }
    // позиция i-ой карты, ряд всегда по центру.
    private Vector3 GetSlot(int index)
    {
        float offset = (index - (cards.Count - 1) * 0.5f ) * spacing;
        return new Vector3(center.x + offset,center.y,center.z);
    }
    private void Update()
    {
        float t = 1f - Mathf.Exp(-smoothSpeed* Time.unscaledDeltaTime);
        for (int i = 0;i<cards.Count;i++)
        {
            if (cards[i]==null) continue;
            cards[i].position=Vector3.Lerp(cards[i].position,GetSlot(i),t);
        }
    }
}
