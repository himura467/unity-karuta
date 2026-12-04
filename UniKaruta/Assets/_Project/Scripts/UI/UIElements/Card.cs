using System;
using R3;
using UniKaruta.Framework.Scripts.UI.Extensions;
using UnityEngine.UIElements;

namespace UniKaruta.Scripts.UI.UIElements
{
    public class Card : VisualElement
    {
        private const string RootClassName = "card";
        private const string LabelClassName = RootClassName + "__label";
        private const string FaceDownModifierClassName = RootClassName + "--face-down";
        private const string TargetedModifierClassName = RootClassName + "--targeted";
        private const string TakenModifierClassName = RootClassName + "--taken";

        private readonly Label _label;

        public Card()
        {
            AddToClassList(RootClassName);

            _label = new Label();
            _label.AddToClassList(LabelClassName);
            Add(_label);
        }

        public Card(int cardId, string text) : this()
        {
            CardId = cardId;
            _label.text = text;
        }

        public int CardId { get; private set; }

        public Observable<Unit> OnPointerDown => this.OnPointerDownAsObservable();

        public void SetFaceDown(bool isFaceDown) => EnableInClassList(FaceDownModifierClassName, isFaceDown);

        public void SetTargeted(bool isTargeted) => EnableInClassList(TargetedModifierClassName, isTargeted);

        public void SetTaken(bool isTaken) => EnableInClassList(TakenModifierClassName, isTaken);

        public IDisposable BindTaken(Observable<bool> taken) => taken.Subscribe(SetTaken);

        public new class UxmlFactory : UxmlFactory<Card, UxmlTraits> { }

        public new class UxmlTraits : VisualElement.UxmlTraits
        {
            private readonly UxmlIntAttributeDescription _cardId = new() { name = "card-id", defaultValue = -1 };
            private readonly UxmlStringAttributeDescription _text = new() { name = "text", defaultValue = string.Empty };

            public override void Init(VisualElement ve, IUxmlAttributes bag, CreationContext cc)
            {
                base.Init(ve, bag, cc);
                var cardId = _cardId.GetValueFromBag(bag, cc);
                var text = _text.GetValueFromBag(bag, cc);
                var card = (Card)ve;
                card.CardId = cardId;
                card._label.text = text;
            }
        }
    }
}
