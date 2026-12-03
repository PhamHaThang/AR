using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RungChuongVang
{
    public sealed class ChapterOneTap : MonoBehaviour, IPointerClickHandler
    {
        internal Action Tapped;

        public void OnPointerClick(PointerEventData pointer)
        {
            if (pointer.button == PointerEventData.InputButton.Left) Tapped?.Invoke();
        }
    }
}
