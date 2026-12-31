// Browser side of Fuju.Camera: an Emscripten JavaScript library linked into dotnet.native.js via --js-library
// (FujuWebScriptLibrary in Fuju.Camera.csproj). getUserMedia opens a camera into a hidden <video> element, which is registered with the
// web host's external image table; each new video frame is reported to C#, which draws the element as an external
// texture. Calls from C# and the callbacks into C# all run on the page's main thread.

addToLibrary({
  $FujuCamera: {
    callbacks: null,
    scratch: 0,
    scratchChars: 0,
    permission: 0, // 0 not determined, 1 granted, 2 denied: CameraPermission in C#
    devices: [],
    streams: new Map(),

    // Callback slots matching BrowserCamera.Callbacks in C#.
    SCRATCH: 0,
    CHANGED: 1,
    PERMISSION: 2,
    FRAME: 3,
    FAILED: 4,

    // Failure codes matching CameraFailure in C#.
    IN_USE: 0,
    DISCONNECTED: 1,
    DENIED: 2,
    OTHER: 3,

    call(slot, ...args) {
      return FujuCamera.callbacks[slot](...args);
    },

    // Runs a callback outside the current call stack, so that C# is never re-entered from a call it made.
    later(fn) {
      queueMicrotask(fn);
    },

    changed() {
      FujuCamera.later(() => FujuCamera.call(FujuCamera.CHANGED));
    },

    writeText(s) {
      if (s.length > FujuCamera.scratchChars) {
        const pointer = FujuCamera.call(FujuCamera.SCRATCH, s.length);
        if (!pointer) return -1;
        FujuCamera.scratch = pointer;
        FujuCamera.scratchChars = s.length;
      }
      let index = FujuCamera.scratch >> 1;
      for (let i = 0; i < s.length; i++) HEAPU16[index++] = s.charCodeAt(i);
      return s.length;
    },

    // The rejections of getUserMedia (W3C Media Capture and Streams, https://w3c.github.io/mediacapture-main/):
    // NotAllowedError when permission is refused or the document may not use the camera, NotReadableError when a
    // lock of the system, another program or page prevents access, NotFoundError when no device fits,
    // OverconstrainedError when the asked deviceId fits none, AbortError for any other failure. MDN's getUserMedia
    // page adds SecurityError, where the page's settings turn capture off.
    failure(error) {
      const name = error && error.name;
      if (name === 'NotAllowedError' || name === 'SecurityError') return FujuCamera.DENIED;
      if (name === 'NotReadableError') return FujuCamera.IN_USE;
      if (name === 'NotFoundError' || name === 'OverconstrainedError') return FujuCamera.DISCONNECTED;
      return FujuCamera.OTHER;
    },

    async watchPermission() {
      if (!navigator.permissions || !navigator.permissions.query) return;
      try {
        const status = await navigator.permissions.query({ name: 'camera' });
        const read = () => {
          FujuCamera.permission = status.state === 'granted' ? 1 : status.state === 'denied' ? 2 : 0;
        };
        read();
        status.onchange = () => {
          read();
          FujuCamera.enumerate();
        };
        FujuCamera.changed();
      } catch (e) {
        // This browser cannot be asked (Firefox, for one): the state stays not determined until a request answers.
      }
    },

    async enumerate() {
      const media = navigator.mediaDevices;
      if (!media || !media.enumerateDevices) return;
      try {
        // Until the page has captured, the spec gives one entry of each kind with an empty deviceId and label, and
        // getCapabilities() an empty dictionary: that entry stands for the default camera, opened without a deviceId.
        const all = await media.enumerateDevices();
        const seen = new Set();
        FujuCamera.devices = all.filter((d) => d.kind === 'videoinput' && !seen.has(d.deviceId) && seen.add(d.deviceId)).map((d) => {
          let facing = 0;
          let width = 0;
          let height = 0;
          let rate = 0;
          // InputDeviceInfo.getCapabilities(): MediaTrackCapabilities, width and height ULongRange, frameRate
          // DoubleRange, facingMode a sequence of "user", "environment", "left", "right".
          if (typeof d.getCapabilities === 'function') {
            const c = d.getCapabilities();
            const mode = c.facingMode && c.facingMode[0];
            facing = mode === 'user' ? 1 : mode === 'environment' ? 2 : 0;
            width = c.width && c.width.max ? c.width.max : 0;
            height = c.height && c.height.max ? c.height.max : 0;
            rate = c.frameRate && c.frameRate.max ? c.frameRate.max : 0;
          }
          return { id: d.deviceId, label: d.label || '', facing, width, height, rate };
        });
      } catch (e) {
        FujuCamera.devices = [];
      }
      FujuCamera.changed();
    },

    close(s) {
      s.closed = true;
      if (s.media) for (const track of s.media.getTracks()) track.stop();
      if (s.handle && globalThis.__fujuExternalImages) globalThis.__fujuExternalImages.unregister(s.handle);
      if (s.video) {
        s.video.srcObject = null;
        s.video.remove();
      }
    },

    fail(s, code) {
      if (s.closed || s.failed) return;
      s.failed = true;
      FujuCamera.later(() => {
        if (!s.closed) FujuCamera.call(FujuCamera.FAILED, s.id, code);
      });
    },

    watchFrames(s) {
      const video = s.video;
      const report = () => {
        if (s.closed) return;
        if (video.videoWidth > 0 && video.videoHeight > 0) {
          FujuCamera.call(FujuCamera.FRAME, s.id, s.handle, video.videoWidth, video.videoHeight);
        }
      };
      if (typeof video.requestVideoFrameCallback === 'function') {
        const next = () => {
          if (s.closed) return;
          report();
          video.requestVideoFrameCallback(next);
        };
        video.requestVideoFrameCallback(next);
      } else {
        // Without frame callbacks, every display frame is reported: the texture is then copied that often.
        const next = () => {
          if (s.closed) return;
          report();
          requestAnimationFrame(next);
        };
        requestAnimationFrame(next);
      }
    },
  },

  fuju_camera_init__deps: ['$FujuCamera'],
  fuju_camera_init: (callbacks, count, scratch, scratchChars) => {
    FujuCamera.callbacks = [];
    for (let i = 0; i < count; i++) {
      const pointer = HEAPU32[(callbacks >> 2) + i];
      FujuCamera.callbacks.push({{{ makeDynCall('v', 'pointer') }}});
    }
    FujuCamera.scratch = scratch;
    FujuCamera.scratchChars = scratchChars;
    const media = navigator.mediaDevices;
    if (media && media.addEventListener) media.addEventListener('devicechange', () => FujuCamera.enumerate());
    FujuCamera.watchPermission();
    FujuCamera.enumerate();
  },

  fuju_camera_supported__deps: ['$FujuCamera'],
  fuju_camera_supported: () => {
    const media = navigator.mediaDevices;
    return media && typeof media.getUserMedia === 'function' && globalThis.isSecureContext !== false ? 1 : 0;
  },

  fuju_camera_permission__deps: ['$FujuCamera'],
  fuju_camera_permission: () => FujuCamera.permission,

  fuju_camera_request__deps: ['$FujuCamera'],
  fuju_camera_request: () => {
    navigator.mediaDevices.getUserMedia({ video: true }).then(
      (media) => {
        for (const track of media.getTracks()) track.stop();
        FujuCamera.permission = 1;
        FujuCamera.call(FujuCamera.PERMISSION, 1);
        FujuCamera.enumerate();
      },
      (error) => {
        const code = FujuCamera.failure(error);
        // Refused by the user or the page's policy: denied. Anything else (no camera, a camera in use) leaves the
        // question unanswered.
        if (code === FujuCamera.DENIED) FujuCamera.permission = 2;
        FujuCamera.call(FujuCamera.PERMISSION, FujuCamera.permission);
      });
  },

  // Writes the cameras into the scratch buffer, one a line ("\x1e"), fields apart ("\x1f"): id, label, facing (0
  // unknown, 1 user, 2 environment), largest width, largest height, highest frame rate (0 where not known). Returns
  // the length in characters, or -1.
  fuju_camera_list__deps: ['$FujuCamera'],
  fuju_camera_list: () => {
    const lines = FujuCamera.devices.map((d) => [d.id, d.label, d.facing, d.width, d.height, d.rate].join('\x1f'));
    return FujuCamera.writeText(lines.join('\x1e'));
  },

  fuju_camera_open__deps: ['$FujuCamera', '$UTF16ToString'],
  fuju_camera_open: (id, deviceId, deviceIdLength, width, height, frameRate) => {
    const device = UTF16ToString(deviceId, deviceIdLength * 2);
    const s = { id, closed: false, failed: false, media: null, video: null, handle: 0 };
    FujuCamera.streams.set(id, s);
    // MediaTrackConstraints: deviceId exact (ConstrainDOMString), the size and rate ideal (ConstrainULong,
    // ConstrainDouble), so that the browser picks the nearest the camera has.
    const video = {};
    if (device.length > 0) video.deviceId = { exact: device };
    if (width > 0) video.width = { ideal: width };
    if (height > 0) video.height = { ideal: height };
    if (frameRate > 0) video.frameRate = { ideal: frameRate };
    navigator.mediaDevices.getUserMedia({ video }).then(
      (media) => {
        if (s.closed) {
          for (const track of media.getTracks()) track.stop();
          return;
        }
        s.media = media;
        // A camera opened is a camera allowed, also where the Permissions API cannot say (Firefox): remembered like a request's outcome.
        if (FujuCamera.permission === 0) {
          FujuCamera.permission = 1;
          FujuCamera.call(FujuCamera.PERMISSION, 1);
        }
        const element = document.createElement('video');
        element.muted = true;
        element.playsInline = true;
        element.autoplay = true;
        element.setAttribute('aria-hidden', 'true');
        element.style.cssText = 'position:fixed;left:0;top:0;width:1px;height:1px;opacity:0;pointer-events:none';
        element.srcObject = media;
        document.body.appendChild(element);
        s.video = element;
        const registry = globalThis.__fujuExternalImages;
        s.handle = registry ? registry.register(element) : 0;
        if (!s.handle) {
          FujuCamera.fail(s, FujuCamera.OTHER);
          return;
        }
        for (const track of media.getVideoTracks()) {
          track.addEventListener('ended', () => FujuCamera.fail(s, FujuCamera.DISCONNECTED));
        }
        element.play().catch(() => {});
        FujuCamera.watchFrames(s);
      },
      (error) => {
        if (FujuCamera.failure(error) === FujuCamera.DENIED) FujuCamera.permission = 2;
        FujuCamera.fail(s, FujuCamera.failure(error));
      });
  },

  fuju_camera_close__deps: ['$FujuCamera'],
  fuju_camera_close: (id) => {
    const s = FujuCamera.streams.get(id);
    if (!s) return;
    FujuCamera.streams.delete(id);
    FujuCamera.close(s);
  },

  // Reads the current picture of a stream into opaque premultiplied RGBA of the given size; 1 if it could.
  fuju_camera_read__deps: ['$FujuCamera'],
  fuju_camera_read: (id, pixels, width, height) => {
    const s = FujuCamera.streams.get(id);
    if (!s || !s.video || width <= 0 || height <= 0) return 0;
    try {
      const canvas = typeof OffscreenCanvas === 'function' ? new OffscreenCanvas(width, height) : document.createElement('canvas');
      canvas.width = width;
      canvas.height = height;
      const context = canvas.getContext('2d');
      context.drawImage(s.video, 0, 0, width, height);
      const image = context.getImageData(0, 0, width, height);
      HEAPU8.set(image.data, pixels);
      return 1;
    } catch (e) {
      return 0;
    }
  },
});
