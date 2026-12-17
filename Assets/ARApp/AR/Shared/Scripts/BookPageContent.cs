using UnityEngine;

namespace RungChuongVang
{
    public abstract class BookPageContent : MonoBehaviour
    {
        public BookPageScanner.Chapter Chapter { get; internal set; }
        internal event System.Action<BookPageContent> MissionCompleted;
        protected void CompleteMission() => MissionCompleted?.Invoke(this);
        public const float PageWidth = .22f;
        public const float PageHeight = .27f;
        public Transform Stage { get; protected set; }
        private ChapterSpatialHud spatialHud;
        internal ChapterSpatialHud GetSpatialHud(Camera camera) =>
            spatialHud ??= new ChapterSpatialHud(Stage, camera, Chapter);
        internal abstract void Prepare(Camera camera);
        internal virtual void FramePreview(Camera camera, Renderer page) => BookPageScanner.FrameFromReader(camera, page);
        internal virtual void Tick() { }
    }
}
