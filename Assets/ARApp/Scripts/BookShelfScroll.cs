using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RungChuongVang
{
    internal sealed class BookShelfScroll : ScrollRect
    {
        private ScrollRect parentScroll;
        private bool verticalDrag;

        public override void OnInitializePotentialDrag(PointerEventData data)
        {
            parentScroll = transform.parent.GetComponentInParent<ScrollRect>();
            base.OnInitializePotentialDrag(data);
            parentScroll?.OnInitializePotentialDrag(data);
        }

        public override void OnBeginDrag(PointerEventData data)
        {
            verticalDrag = parentScroll != null && Mathf.Abs(data.delta.y) > Mathf.Abs(data.delta.x);
            if (verticalDrag)
                parentScroll.OnBeginDrag(data);
            else
                base.OnBeginDrag(data);
        }

        public override void OnDrag(PointerEventData data)
        {
            if (verticalDrag)
                parentScroll.OnDrag(data);
            else
                base.OnDrag(data);
        }

        public override void OnEndDrag(PointerEventData data)
        {
            if (verticalDrag)
                parentScroll.OnEndDrag(data);
            else
                base.OnEndDrag(data);
        }

        public override void OnScroll(PointerEventData data)
        {
            var outerScroll = transform.parent.GetComponentInParent<ScrollRect>();
            if (outerScroll != null && Mathf.Abs(data.scrollDelta.y) >= Mathf.Abs(data.scrollDelta.x))
                outerScroll.OnScroll(data);
            else
                base.OnScroll(data);
        }
    }
}
