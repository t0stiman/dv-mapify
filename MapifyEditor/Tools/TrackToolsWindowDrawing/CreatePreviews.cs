using Mapify.Editor.Utils;
using System.Collections.Generic;
using UnityEngine;
using static Mapify.Editor.Tools.ToolEnums;

#if UNITY_EDITOR
namespace Mapify.Editor.Tools
{
    public partial class TrackToolsWindow
    {
        private List<PreviewPointCache> _newCache = new List<PreviewPointCache>();
        private List<PreviewPointCache> _nextCache = new List<PreviewPointCache>();
        private List<PreviewPointCache> _backCache = new List<PreviewPointCache>();

        private void CreatePiecePreviews()
        {
            ClearPreviews();
            DoNullCheck();

            if (!_isOpen)
            {
                return;
            }

            if (_drawNewPreview)
            {
                AttachPoint ap = new AttachPoint(
                    _currentParent ? _currentParent.position : Vector3.zero,
                    _currentParent ? _currentParent.forward : Vector3.forward);

                ap.Handle = ap.Position - ap.Handle;

                if (CheckGrade(ap.GetGrade()))
                {
                    _newCache.Add(new PreviewPointCache(ap));
                    _newCache[0].Tooltip = PreviewPointCache.NewString;
                }
            }

            switch (_selectionType)
            {
                case SelectionType.Track:
                    CacheTracks(_selectedTracks);
                    break;
                case SelectionType.BezierPoint:
                    CachePoints(_selectedPoints);
                    break;
                case SelectionType.Switch:
                    CacheTrack(CurrentSwitch.ThroughTrack);
                    if (IsAllowedCreation(CurrentSwitch.DivergingTrack, false))
                    {
                        _nextCache.Add(new PreviewPointCache(
                            new AttachPoint(CurrentSwitch.DivergingTrack.Curve.Last().position, CurrentSwitch.DivergingTrack.Curve.Last().globalHandle1)));
                        _nextCache[_nextCache.Count - 1].Tooltip = PreviewPointCache.DivString;
                    }
                    break;
                case SelectionType.Turntable:
                    CacheTrack(CurrentTurntable.Track);
                    break;
            }

            switch (_currentPiece)
            {
                case TrackPiece.Straight:
                {
                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);

                    if (_multiTrackMode)
                    {
                        AddMultiTrackStraightPreviews(ref _newCache, false);
                        AddMultiTrackStraightPreviews(ref _nextCache, false);
                        AddMultiTrackStraightPreviews(ref _backCache, true);
                    }

                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = new[]
                            { TrackToolsCreator.Previews.PreviewStraight(
                                cache.Attach.Position, cache.Attach.Handle,
                                _length, _endGrade, out cache.Points, _sampleCount) };
                        }
                    }

                    void AddMultiTrackStraightPreviews(ref List<PreviewPointCache> caches, bool backwards)
                    {
                        int originalCount = caches.Count;

                        for (int c = 0; c < originalCount; c++)
                        {
                            AddParallelPreviews(caches, TrackToolsCreator.GenerateStraightBezier(
                                caches[c].Attach.Position, caches[c].Attach.Handle, _length, _endGrade), backwards);
                        }
                    }
                }
                case TrackPiece.Curve:
                {
                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);

                    if (_multiTrackMode)
                    {
                        AddMultiTrackCurvePreviews(ref _newCache, false);
                        AddMultiTrackCurvePreviews(ref _nextCache, false);
                        AddMultiTrackCurvePreviews(ref _backCache, true);
                    }

                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = new[]
                            {
                                TrackToolsCreator.Previews.PreviewArcCurve(
                                    cache.Attach.Position, cache.Attach.Handle,
                                    _orientation, _radius, _arc, _maxArcPerPoint, _endGrade, out cache.Points, _sampleCount)
                            };
                        }
                    }

                    void AddMultiTrackCurvePreviews(ref List<PreviewPointCache> caches, bool backwards)
                    {
                        int originalCount = caches.Count;

                        for (int c = 0; c < originalCount; c++)
                        {
                            AddParallelPreviews(caches, TrackToolsCreator.GenerateCurveBeziers(
                                caches[c].Attach.Position, caches[c].Attach.Handle,
                                _orientation, _radius, _arc, _maxArcPerPoint, _endGrade), backwards);
                        }
                    }
                }
                case TrackPiece.Switch:
                    if (_switchType == SwitchType.Vanilla)
                    {
                        if (!LeftSwitch || !RightSwitch) break;

                        void FillCache(ref List<PreviewPointCache> caches)
                        {
                            foreach (var cache in caches)
                            {
                                cache.Lines = TrackToolsCreator.Previews.PreviewSwitch(GetCurrentSwitchPrefab(),
                                    cache.Attach.Position, cache.Attach.Handle,
                                    _connectingPoint, _sampleCount);
                            }
                        }

                        FillCache(ref _newCache);
                        FillCache(ref _nextCache);
                        FillCache(ref _backCache);
                    }
                    else
                    {
                        void FillCache(ref List<PreviewPointCache> caches)
                        {
                            foreach (var cache in caches)
                            {
                                cache.Lines = TrackToolsCreator.Previews.PreviewCustomSwitch(
                                    cache.Attach.Position, cache.Attach.Handle, _switchBranchesCount, _radius, _arc, _endGrade, _sampleCount);
                            }
                        }

                        FillCache(ref _newCache);
                        FillCache(ref _nextCache);
                        FillCache(ref _backCache);
                    }

                    break;
                case TrackPiece.Yard:
                {
                    if (!LeftSwitch || !RightSwitch) break;

                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);
                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = TrackToolsCreator.Previews.PreviewYard(LeftSwitch, RightSwitch,
                                cache.Attach.Position, cache.Attach.Handle,
                                _orientation, _trackDistance, _yardOptions, _sampleCount);
                        }
                    }
                }
                case TrackPiece.Turntable:
                {
                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);
                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = TrackToolsCreator.Previews.PreviewTurntable(
                                cache.Attach.Position, cache.Attach.Handle,
                                _turntableOptions, _sampleCount);
                        }
                    }
                }
                case TrackPiece.Special:
                    SpecialPreviews();
                    break;
            }
        }

        private void SpecialPreviews()
        {
            switch (_currentSpecial)
            {
                case SpecialTrackPiece.Buffer:
                    break;
                case SpecialTrackPiece.SwitchCurve:
                {
                    if (!LeftSwitch || !RightSwitch) break;

                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);
                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = new Vector3[1][];
                            System.Array.Copy(TrackToolsCreator.Previews.PreviewSwitch(GetCurrentSwitchPrefab(),
                                cache.Attach.Position, cache.Attach.Handle,
                                _connectingPoint, _sampleCount), 1, cache.Lines, 0, 1);
                        }
                    }
                }
                case SpecialTrackPiece.Connect2:
                    {
                        BezierPoint p0 = null;
                        BezierPoint p1 = null;

                        switch (_selectionType)
                        {
                            case SelectionType.Track:
                                p0 = _useHandle2Start ? _selectedTracks[0].Curve[0] : _selectedTracks[0].Curve.Last();
                                if (_selectedTracks.Length > 1)
                                {
                                    p1 = _useHandle2End ? _selectedTracks[1].Curve[0] : _selectedTracks[1].Curve.Last();
                                }
                                break;
                            case SelectionType.BezierPoint:
                                p0 = _selectedPoints[0];
                                if (_selectedPoints.Length > 1)
                                {
                                    p1 = _selectedPoints[1];
                                }
                                break;
                            case SelectionType.None:
                            default:
                                break;
                        }

                        if (p0)
                        {
                            AttachPoint a0 = new AttachPoint(p0.position,
                                _useHandle2Start ? p0.globalHandle2 : p0.globalHandle1);

                            _nextCache.Add(new PreviewPointCache(a0));
                            _nextCache[0].Points = new Vector3[] { a0.Position,
                                MathHelper.MirrorAround(a0.Handle, a0.Position) };

                            _nextCache[0].Lines = new Vector3[][] { _nextCache[0].Points };
                            _nextCache[0].DrawButton = false;
                        }

                        if (p0 && p1)
                        {
                            AttachPoint a1 = new AttachPoint(p1.position,
                                _useHandle2End ? p1.globalHandle2 : p1.globalHandle1);

                            _backCache.Add(new PreviewPointCache(a1));
                            _backCache[0].Points = new Vector3[] { a1.Position,
                                MathHelper.MirrorAround(a1.Handle, a1.Position) };

                            _backCache[0].Lines = new Vector3[][] { _backCache[0].Points };
                            _backCache[0].DrawButton = false;

                            _newCache[0].Lines = new Vector3[][] { TrackToolsCreator.Previews.PreviewConnect2(
                                p0.position,
                                _useHandle2Start ? p0.globalHandle2 : p0.globalHandle1,
                                p1.position,
                                _useHandle2End ? p1.globalHandle2 : p1.globalHandle1,
                                _lengthMultiplier,
                                _sampleCount) };
                        }
                    }
                    break;
                case SpecialTrackPiece.Crossover:
                {
                    if (!LeftSwitch || !RightSwitch) break;

                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);
                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = TrackToolsCreator.Previews.PreviewCrossover(GetCurrentSwitchPrefab(),
                                cache.Attach.Position, cache.Attach.Handle,
                                _orientation, _trackDistance, _isTrailing, _switchDistance, _sampleCount);
                        }
                    }
                }
                case SpecialTrackPiece.ScissorsCrossover:
                {
                    if (!LeftSwitch || !RightSwitch) break;

                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);
                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = TrackToolsCreator.Previews.PreviewScissorsCrossover(LeftSwitch, RightSwitch,
                                cache.Attach.Position, cache.Attach.Handle,
                                _orientation, _trackDistance, _switchDistance, _sampleCount);
                        }
                    }
                }
                case SpecialTrackPiece.DoubleSlip:
                {
                    if (!LeftSwitch || !RightSwitch) break;

                    FillCache(ref _newCache);
                    FillCache(ref _nextCache);
                    FillCache(ref _backCache);
                    break;

                    void FillCache(ref List<PreviewPointCache> caches)
                    {
                        foreach (var cache in caches)
                        {
                            cache.Lines = TrackToolsCreator.Previews.PreviewDoubleSlip(LeftSwitch, RightSwitch,
                                cache.Attach.Position, cache.Attach.Handle,
                                _orientation, _crossAngle, _sampleCount);
                        }
                    }
                }
            }
        }

        // Adds a preview without a creation button for every parallel track of the main curve.
        private void AddParallelPreviews(List<PreviewPointCache> caches, SimpleBezier[] mainCurves, bool backwards)
        {
            var (leftCount, rightCount) = GetParallelCounts(backwards);

            foreach (var (toLeft, offset) in TrackToolsCreator.GetParallelOffsets(leftCount, rightCount, _parallelTrackSpacing))
            {
                SimpleBezier[] offsetCurves = TrackToolsCreator.OffsetBeziers(mainCurves, offset, toLeft);
                List<Vector3> points = new List<Vector3>();

                foreach (SimpleBezier curve in offsetCurves)
                {
                    points.AddRange(curve.Sample(_sampleCount));
                }

                var previewCache = new PreviewPointCache(new AttachPoint(offsetCurves[0].P0, offsetCurves[0].P1));
                previewCache.Lines = new[] { points.ToArray() };
                previewCache.DrawButton = false;
                caches.Add(previewCache);
            }
        }

        private void ClearPreviews()
        {
            _newCache.Clear();
            _nextCache.Clear();
            _backCache.Clear();

            TrackToolsCreator.Previews.CachedYard = null;
        }

        private void CacheTracks(Track[] tracks)
        {
            for (var i = 0; i < tracks.Length; i++)
            {
                var track = tracks[i];
                CacheTrack(track, i == 0);
            }
        }

        private void CacheTrack(Track track, bool isPrimarySelection = true)
        {
            if (IsAllowedCreation(track, false))
            {
                _nextCache.Add(new PreviewPointCache(
                    new AttachPoint(track.Curve.Last().position, track.Curve.Last().globalHandle1),
                    drawButton: isPrimarySelection
                ));
                _nextCache[0].Tooltip = PreviewPointCache.NextString;
            }
            if (IsAllowedCreation(track, true))
            {
                _backCache.Add(new PreviewPointCache(
                    new AttachPoint(track.Curve[0].position, track.Curve[0].globalHandle2),
                    drawButton: isPrimarySelection
                ));
                _backCache[0].Tooltip = PreviewPointCache.BackString;
            }
        }

        private void CachePoints(BezierPoint[] points)
        {
            for (var i = 0; i < points.Length; i++)
            {
                CachePoint(points[i], i == 0);
            }
        }

        private void CachePoint(BezierPoint point, bool isPrimarySelection = true)
        {
            if (!Mathf.Approximately(point.handle1.sqrMagnitude, 0) &&
                CheckGrade(point.GetGradeBackwards()))
            {
                _nextCache.Add(new PreviewPointCache(
                    new AttachPoint(point.position, point.globalHandle1),
                    drawButton: isPrimarySelection
                    ));
                _nextCache[0].Tooltip = PreviewPointCache.NextString;
            }
            if (!Mathf.Approximately(point.handle2.sqrMagnitude, 0) &&
                CheckGrade(point.GetGradeForwards()))
            {
                _backCache.Add(new PreviewPointCache(
                    new AttachPoint(point.position, point.globalHandle2),
                    drawButton: isPrimarySelection
                ));
                _backCache[0].Tooltip = PreviewPointCache.BackString;
            }
        }
    }
}
#endif
