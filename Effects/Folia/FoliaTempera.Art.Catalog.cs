// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void DrawComposition(string kind)
        {
            switch (kind)
            {
                case "duo-split": DuoSplit(); break;
                case "quad-split": QuadSplit(); break;
                case "tri-column": TriColumn(); break;
                case "thirds-stack": ThirdsStack(); break;
                case "checker-quad": CheckerQuad(); break;
                case "corner-wedge": CornerWedge(); break;
                case "diagonal-halves": DiagonalHalves(); break;
                case "cross-axis": CrossAxis(); break;
                case "offset-halves": OffsetHalves(); break;
                case "stair-blocks": StairBlocks(); break;
                case "pillar-gap": PillarGap(); break;
                case "corner-quad": CornerQuad(); break;
                case "sliver-stack": SliverStack(); break;
                case "band-strip": BandStrip(); break;
                case "horizon-band": HorizonBand(); break;
                case "deep-dive": DeepDive(); break;
                case "tone-ramp": ToneRamp(); break;
                case "double-band": DoubleBand(); break;
                case "tilt-band": TiltBand(); break;
                case "edge-rails": EdgeRails(); break;
                case "gradient-wall": GradientWall(); break;
                case "terrace": Terrace(); break;
                case "frame-window": FrameWindow(); break;
                case "double-frame": DoubleFrame(); break;
                case "circle-window": CircleWindow(); break;
                case "ladder-frame": LadderFrame(); break;
                case "corner-brackets": CornerBrackets(); break;
                case "inset-box": InsetBox(); break;
                case "bracket-pair": BracketPair(); break;
                case "arch-window": ArchWindow(); break;
                case "grid-cells": GridCells(); break;
                case "keyhole": Keyhole(); break;
                case "poster-panel": PosterPanel(); break;
                case "diamond-stack": DiamondStack(); break;
                case "slash-poster": SlashPoster(); break;
                case "arrow-wedge": ArrowWedge(); break;
                case "edge-bleed": EdgeBleed(); break;
                case "triangle-mass": TriangleMass(); break;
                case "ribbon-cross": RibbonCross(); break;
                case "half-disc": HalfDisc(); break;
                case "stacked-slabs": StackedSlabs(); break;
                case "wedge-pair": WedgePair(); break;
                case "quiet-line": QuietLine(); break;
                case "starfield-dots": StarfieldDots(); break;
                case "ripple-lines": RippleLines(); break;
                case "hair-grid": HairGrid(); break;
                case "margin-rule": MarginRule(); break;
                case "dot-drift": DotDrift(); break;
                case "arc-sweep": ArcSweep(); break;
                case "blank-page": BlankPage(); break;
                case "cinema-scope": Matte(2.39, JitteredFill(.88)); break;
                case "cinema-wide": Matte(1.85, JitteredFill(.84)); break;
                case "cinema-academy": Matte(1.33, JitteredFill(.78)); break;
                case "cinema-square": Matte(1d, JitteredFill(.72)); break;
                case "cinema-portrait": Matte(.75, JitteredFill(.72)); break;
                case "cinema-tall": Matte(.5625, JitteredFill(.72)); break;
                case "cinema-twin": CinemaTwin(); break;
                case "bubble-drift": BubbleDrift(); break;
                case "cloud-window": CloudWindow(); break;
                case "heart-burst": HeartBurst(); break;
                case "sparkle-field": SparkleField(); break;
                case "petal-arc": PetalArc(); break;
                case "scallop-band": ScallopBand(); break;
                case "ribbon-loop": RibbonLoop(); break;
                case "round-plate": RoundPlate(); break;
                case "halo-burst": HaloBurst(); break;
                case "iris-hole": IrisHole(); break;
                case "slot-rail": SlotRail(); break;
                case "punch-row": PunchRow(); break;
                case "film-gate": FilmGate(); break;
                case "cross-vent": CrossVent(); break;
                case "louvre-slats": Louvre(); break;
                case "ring-eye": RingEye(); break;
                case "notch-stack": NotchStack(); break;
                case "wedge-gap": WedgeGap(); break;
                case "dot-sieve": DotSieve(); break;
                case "sight-mark": SightMark(); break;
                case "dial-scale": DialScale(); break;
                case "chevron-run": ChevronRun(); break;
                case "tally-column": TallyColumn(); break;
                case "grid-focus": GridFocus(); break;
                case "axis-caps": AxisCaps(); break;
                case "strobe-slats": StrobeSlats(); break;
                case "offset-plate": OffsetPlate(); break;
                case "radial-comb": RadialComb(); break;
                case "bracket-target": BracketTarget(); break;
                case "flow-channel": FlowChannel(); break;
                case "twin-channel": TwinChannel(); break;
                case "reed-run": ReedRun(); break;
                case "taper-channel": TaperChannel(); break;
                case "chain-ports": ChainPorts(); break;
                case "dash-channel": DashChannel(); break;
                case "window-run": WindowRun(); break;
                case "bridge-span": BridgeSpan(); break;
                case "braid-channel": BraidChannel(); break;
                case "port-ladder": PortLadder(); break;
                case "apex-mass": ApexMass(); break;
                case "ziggurat": Ziggurat(); break;
                case "slab-wall": SlabWall(); break;
                case "cantilever": Cantilever(); break;
                case "pylon-pair": PylonPair(); break;
                case "bunker-slit": BunkerSlit(); break;
                case "plinth-stack": PlinthStack(); break;
                case "buttress-run": ButtressRun(); break;
                case "void-core": VoidCore(); break;
                case "shear-block": ShearBlock(); break;
                case "ridge-line": RidgeLine(); break;
                case "chasm": Chasm(); break;
                case "overhang": Overhang(); break;
                case "step-well": StepWell(); break;
                case "pier-row": PierRow(); break;
                case "revetment": Revetment(); break;
                case "tower-crop": TowerCrop(); break;
                case "lintel": Lintel(); break;
                case "rubble-fan": RubbleFan(); break;
                case "gnomon": Gnomon(); break;
                case "monogatari-card": MonogatariCard(); break;
                case "monogatari-rule": MonogatariRule(); break;
                case "monogatari-edge": MonogatariEdge(); break;
                case "monogatari-stack": MonogatariStack(); break;
                case "monogatari-flash": MonogatariFlash(); break;
                default: DuoSplit(); break;
            }
        }
    }
}
