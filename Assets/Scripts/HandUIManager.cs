using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class HandUIManager : MonoBehaviour
{
    [SerializeField] private CardView cardPrefab;
    [SerializeField] private Transform handContainer;
    [SerializeField] private int startingCardsCount = 5;

    private readonly List<CardView> cardsInHand = new List<CardView>();

    private void Start()
    {
        for (int i = 0; i < startingCardsCount; i++)
        {
            AddCard();
        }
    }

    private void Update()
    {
        // Для проверки в игре: A добавляет карту, R удаляет последнюю карту
        if (Keyboard.current != null)
        {
            if (Keyboard.current.aKey.wasPressedThisFrame)
            {
                AddCard();
            }

            if (Keyboard.current.rKey.wasPressedThisFrame)
            {
                RemoveLastCard();
            }
        }
    }

    public CardView AddCard()
    {
        if (cardPrefab == null || handContainer == null) return null;

        CardView newCard = Instantiate(cardPrefab, handContainer);
        cardsInHand.Add(newCard);
        return newCard;
    }

    public void RemoveCard(CardView card)
    {
        if (card == null) return;

        if (cardsInHand.Remove(card))
        {
            Destroy(card.gameObject);
        }
    }

    public void RemoveCardAt(int index)
    {
        if (index < 0 || index >= cardsInHand.Count) return;

        CardView card = cardsInHand[index];
        cardsInHand.RemoveAt(index);
        Destroy(card.gameObject);
    }

    public void RemoveLastCard()
    {
        if (cardsInHand.Count == 0) return;
        RemoveCardAt(cardsInHand.Count - 1);
    }
}