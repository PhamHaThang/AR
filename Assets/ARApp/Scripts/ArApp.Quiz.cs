using System;
using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        [Serializable]
        private sealed class QuizChoice
        {
            public UiShape shadow, face, badge;
            public Text letter, label;
        }

        [SerializeField] private QuizChoice[] quizChoices;
        private static readonly Color CardBorder = new Color32(239, 226, 196, 255);
        private static readonly Color LeafShadow = new Color32(121, 151, 52, 255);
        private static readonly Color BadgeFill = new Color32(238, 255, 199, 255);

        private static Rect QuizChoiceBounds(int index)
            => new(16 + 191 * (index % 2), 534 + 100 * (index / 2), 179, 86);

        private void BuildQuizChoices()
        {
            string[] answers = { "Thành phố\nTừ Điển", "Vùng Mong Đợi", "Biển Tri Thức", "Thung lũng\nÂm Thanh" };
            quizChoices = new QuizChoice[answers.Length];
            for (int i = 0; i < answers.Length; i++)
            {
                RectTransform box = Place(Root(ScreenId.Quiz), $"Đáp án {(char)('A' + i)}", QuizChoiceBounds(i));
                float inset = i == 0 ? 11 : 12;
                var choice = new QuizChoice
                {
                    shadow = Shape(box, "Bóng", new Rect(0, 5, 179, 86), SettingsShadow, 22),
                    face = Shape(box, "Thẻ", new Rect(0, 0, 179, 86), Color.white, 22, CardBorder, 2),
                    badge = Shape(box, "Nền ký hiệu", new Rect(inset, 28, 30, 30), BadgeFill, 15),
                    letter = Label(box, "Ký hiệu", new Rect(inset, 28, 30, 30), ((char)('A' + i)).ToString(),
                        16, DeepGreen, heading: true),
                    label = Label(box, "Nội dung", new Rect(inset + 38, 0, 126, 86), answers[i],
                        16, Ink, TextAnchor.MiddleLeft, heading: true)
                };
                choice.letter.font = heavyTitleFont;
                choice.label.lineSpacing = 1.34f * titleFont.fontSize / titleFont.lineHeight;
                var textShadow = choice.label.gameObject.AddComponent<Shadow>();
                textShadow.effectColor = DeepGreen;
                textShadow.effectDistance = new Vector2(0, -1.5f);
                quizChoices[i] = choice;
            }
            PaintQuizChoices(1);
        }

        private void PaintQuizChoices(int selected)
        {
            for (int i = 0; i < quizChoices.Length; i++)
            {
                bool active = i == selected;
                QuizChoice choice = quizChoices[i];
                choice.shadow.color = active ? LeafShadow : SettingsShadow;
                choice.face.color = active ? Green : Color.white;
                choice.face.border = active ? Green : CardBorder;
                choice.face.SetVerticesDirty();
                choice.badge.color = active ? Color.white : BadgeFill;
                choice.label.color = active ? Color.white : Ink;
                choice.label.GetComponent<Shadow>().enabled = active;
            }
        }
    }
}
