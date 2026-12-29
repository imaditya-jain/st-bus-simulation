"""Frame-accurate access to the source recording through GStreamer (seek + appsink).

The recording is variable-frame-rate (~21 fps captured, ~13 unique fps from the game), so a Clip keeps the
decoded frames with their real timestamps and drops exact duplicates; callers ask for "the frame on screen at
source time s" (hold) or a blend of the two unique frames around s (used only for slow motion).
"""
import gi
gi.require_version('Gst', '1.0')
from gi.repository import Gst
from PIL import Image, ImageChops, ImageStat

Gst.init(None)
SRC = "/home/aditya/Documents/Projects/st-simulation/Screen_Recording_20261213_135724_ST Bus Sim.mp4"
SW, SH = 2340, 1080


class Clip:
    """Sequential reader for one source range [t0, t1] (seconds)."""

    def __init__(self, t0, t1, src=SRC):
        self.t0, self.t1 = t0, t1
        self.p = Gst.parse_launch(
            f'filesrc location="{src}" ! qtdemux name=d d.video_0 ! queue ! h264parse ! avdec_h264 max-threads=4 ! '
            f'videoconvert ! video/x-raw,format=RGB ! appsink name=s sync=false max-buffers=6')
        self.sink = self.p.get_by_name('s')
        self.p.set_state(Gst.State.PAUSED)
        self.p.get_state(10 * Gst.SECOND)
        start = max(0.0, t0 - 0.25)
        self.p.seek_simple(Gst.Format.TIME, Gst.SeekFlags.FLUSH | Gst.SeekFlags.ACCURATE, int(start * Gst.SECOND))
        self.p.get_state(10 * Gst.SECOND)
        self.p.set_state(Gst.State.PLAYING)
        self.frames = []          # [(pts, Image)] unique frames, ascending
        self._small = None
        self.eos = False

    def _pull(self):
        if self.eos:
            return False
        smp = self.sink.emit('try-pull-sample', 5 * Gst.SECOND)
        if smp is None:
            self.eos = True
            return False
        buf = smp.get_buffer()
        caps = smp.get_caps().get_structure(0)
        w, h = caps.get_value('width'), caps.get_value('height')
        pts = buf.pts / Gst.SECOND
        ok, mi = buf.map(Gst.MapFlags.READ)
        img = Image.frombytes('RGB', (w, h), bytes(mi.data))
        buf.unmap(mi)
        small = img.resize((96, 44), Image.BILINEAR).convert('L')
        if self._small is not None and self.frames:
            d = ImageStat.Stat(ImageChops.difference(small, self._small)).mean[0]
            if d < 0.05:      # exact duplicate written by the screen recorder: keep the first timestamp
                return True
        self._small = small
        self.frames.append((pts, img))
        return True

    def _ensure(self, s):
        while (not self.frames or self.frames[-1][0] <= s) and not self.eos:
            self._pull()

    def trim(self, s):
        i = 0
        while i + 1 < len(self.frames) and self.frames[i + 1][0] <= s:
            i += 1
        if i > 0:
            del self.frames[:i]

    def at(self, s, blend=False):
        self._ensure(s)
        fr = self.frames
        if not fr:
            raise RuntimeError(f"no frames for {s}")
        i = 0
        while i + 1 < len(fr) and fr[i + 1][0] <= s:
            i += 1
        if not blend or i + 1 >= len(fr):
            return fr[i][1]
        ta, a = fr[i]
        tb, b = fr[i + 1]
        w = (s - ta) / max(1e-6, tb - ta)
        w = min(1.0, max(0.0, w))
        if w < 0.04:
            return a
        if w > 0.96:
            return b
        return Image.blend(a, b, w)

    def close(self):
        self.p.set_state(Gst.State.NULL)
        self.frames = []


def grab(t):
    c = Clip(t, t + 0.5)
    im = c.at(t).copy()
    c.close()
    return im
