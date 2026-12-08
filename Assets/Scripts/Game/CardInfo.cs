using UnityEngine;

// Что это за карта на столе: её логическая карта из колоды (BuildingCard) и через
// неё — постройка, которую она ставит. Заполняется фабрикой при создании карты.
public class CardInfo : MonoBehaviour
{
    public BuildingCard Card { get; private set; }

    public Stokehold.BuildingData Data { get { return Card != null ? Card.Data : null; } }

    public void Init(BuildingCard card)
    {
        Card = card;
    }
}
