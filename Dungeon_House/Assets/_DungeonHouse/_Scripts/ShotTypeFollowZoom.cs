using System;
using System.Reflection;
using UnityEngine;
using GameCreator.Runtime.Common;

namespace GameCreator.Runtime.Cameras
{
    [Title("Follow Target (Zoom)")]
    [Category("Follow Target Zoom")]
    [Image(typeof(IconShotFollow), ColorTheme.Type.Blue)]

    [Description("Follows the target from a certain distance and allows zooming in and out. " +
                 "Can Zoom turns the mouse-wheel zoom on or off, Max Zoom limits how far out it goes")]

    [Serializable]
    public class ShotTypeFollowZoom : TShotTypeLook
    {
        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private ShotSystemZoom m_Zoom;
        [SerializeField] private ShotSystemFollowZoom m_ShotSystemFollowZoom;

        // DEMON INCURSION: zoom on/off and a zoom limit, e.g. from global variables
        public enum MaxZoomUnit
        {
            [InspectorName("Level (0 = closest, 1 = full distance)")] Level,
            [InspectorName("Distance (metres from the target)")] Distance
        }

        [Tooltip("While false the mouse wheel does nothing and the camera keeps its current zoom")]
        [SerializeField] private PropertyGetBool m_CanZoom = GetBoolTrue.Create;

        [Tooltip("Zoom goes from 0 (closest, at Min Distance) up to this. See Max Zoom Unit")]
        [SerializeField] private PropertyGetDecimal m_MaxZoom = GetDecimalConstantOne.Create;

        [SerializeField] private MaxZoomUnit m_MaxZoomUnit = MaxZoomUnit.Level;

        private static readonly FieldInfo TARGET_ZOOM = typeof(ShotSystemZoom).GetField(
            "m_TargetZoom", BindingFlags.Instance | BindingFlags.NonPublic
        );

        // PROPERTIES: ----------------------------------------------------------------------------

        public ShotSystemZoom Zoom => this.m_Zoom;
        public ShotSystemFollowZoom Follow => this.m_ShotSystemFollowZoom;

        // CONSTRUCTOR: ---------------------------------------------------------------------------

        public ShotTypeFollowZoom()
        {
            this.m_Zoom = new ShotSystemZoom();
            this.m_ShotSystemFollowZoom = new ShotSystemFollowZoom();

            this.m_ShotSystems.Add(this.m_ShotSystemLook.Id, this.m_ShotSystemLook);
            this.m_ShotSystems.Add(this.m_Zoom.Id, this.m_Zoom);
            this.m_ShotSystems.Add(this.m_ShotSystemFollowZoom.Id, this.m_ShotSystemFollowZoom);
        }

        // OVERRIDE METHODS: ----------------------------------------------------------------------

        protected override void OnBeforeAwake(ShotCamera shotCamera)
        {
            base.OnBeforeAwake(shotCamera);

            this.m_Zoom?.OnAwake(this);
            this.m_ShotSystemFollowZoom?.OnAwake(this);
        }

        protected override void OnBeforeStart(ShotCamera shotCamera)
        {
            base.OnBeforeStart(shotCamera);

            this.m_Zoom?.OnStart(this);
            this.m_ShotSystemFollowZoom?.OnStart(this);
        }

        protected override void OnBeforeDestroy(ShotCamera shotCamera)
        {
            base.OnBeforeDestroy(shotCamera);

            this.m_Zoom?.OnDestroy(this);
            this.m_ShotSystemFollowZoom?.OnDestroy(this);
        }

        protected override void OnBeforeEnable(TCamera camera)
        {
            base.OnBeforeEnable(camera);

            this.m_Zoom?.OnEnable(this, camera);
            this.m_ShotSystemFollowZoom?.OnEnable(this, camera);
        }

        protected override void OnBeforeDisable(TCamera camera)
        {
            base.OnBeforeDisable(camera);

            this.m_Zoom?.OnDisable(this, camera);
            this.m_ShotSystemFollowZoom?.OnDisable(this, camera);
        }

        protected override void OnBeforeUpdate()
        {
            base.OnBeforeUpdate();

            // Zoom must update first so the follow system reads the current zoom level
            this.UpdateZoom();
            this.m_ShotSystemFollowZoom?.OnUpdate(this);
        }

        // ZOOM LIMITS: ---------------------------------------------------------------------------

        private void UpdateZoom()
        {
            if (this.m_Zoom == null) return;
            if (TARGET_ZOOM == null)
            {
                this.m_Zoom.OnUpdate(this);
                return;
            }

            float before = (float) TARGET_ZOOM.GetValue(this.m_Zoom);
            this.m_Zoom.OnUpdate(this); // reads the mouse wheel into the target zoom

            float target = (float) TARGET_ZOOM.GetValue(this.m_Zoom);
            if (!this.m_CanZoom.Get(this.Args)) target = before;

            target = Mathf.Clamp(target, 0f, this.MaxLevel());
            TARGET_ZOOM.SetValue(this.m_Zoom, target);
        }

        // Max Zoom as a 0-1 zoom level
        private float MaxLevel()
        {
            float max = (float) this.m_MaxZoom.Get(this.Args);
            if (this.m_MaxZoomUnit == MaxZoomUnit.Level) return Mathf.Clamp01(max);

            float minDistance = this.m_Zoom.MinDistance;
            float range = this.m_ShotSystemFollowZoom != null
                ? this.m_ShotSystemFollowZoom.BaseRadius - minDistance
                : 0f;

            if (range <= float.Epsilon) return 1f;
            return Mathf.Clamp01((max - minDistance) / range);
        }

        // GIZMOS: --------------------------------------------------------------------------------

        public override void DrawGizmos(Transform transform)
        {
            base.DrawGizmos(transform);
            if (!Application.isPlaying) return;

            this.m_Zoom?.OnDrawGizmos(this, transform);
            this.m_ShotSystemFollowZoom?.OnDrawGizmos(this, transform);
        }

        public override void DrawGizmosSelected(Transform transform)
        {
            base.DrawGizmosSelected(transform);
            if (!Application.isPlaying) return;

            this.m_Zoom?.OnDrawGizmosSelected(this, transform);
            this.m_ShotSystemFollowZoom?.OnDrawGizmosSelected(this, transform);
        }
    }
}
