mergeInto(LibraryManager.library, {
  $fieldStream: {
    id: 0, blocks: [],
    schedule: function (entry) {
      var node = this.context.createBufferSource();
      node.buffer = entry.buffer;
      node.connect(this.master);
      node.start(this.next, entry.offset);
      entry.node = node;
      entry.start = this.next - entry.offset;
      this.next = entry.start + entry.buffer.duration;
    }
  },
  FieldBlocks__deps: ['$fieldStream', '$WEBAudio'],
  FieldBlocks: function (id, rate, volume, paused) {
    var c = WEBAudio.audioContext, s = fieldStream;
    if (!c || !rate) return 0;
    if (s.id !== id) {
      if (s.master) s.master.disconnect();
      s.id = id;
      s.context = c;
      s.rate = rate;
      s.master = c.createGain();
      s.master.connect(c.destination);
      s.blocks = [];
      s.paused = true;
    }
    var now = c.currentTime;
    s.master.gain.value = volume;
    if (!s.paused) {
      while (s.blocks.length && s.blocks[0].start + s.blocks[0].buffer.duration <= now)
        s.blocks.shift();
    }
    // Preserve the unplayed portion of queued buffers across listener pauses.
    if (paused) {
      if (!s.paused) s.blocks.forEach(function (entry) {
        entry.node.stop();
        entry.offset = Math.max(entry.offset, now - entry.start);
      });
      s.paused = true;
      return 0;
    }
    if (s.paused) {
      s.next = now;
      s.blocks.forEach(function (entry) { s.schedule(entry); });
      s.paused = false;
    }
    s.next = Math.max(s.next, now);
    return Math.ceil((now + 0.1 - s.next) * rate / 1024);
  },
  FieldWrite__deps: ['$fieldStream'],
  FieldWrite: function (ptr, frames) {
    var s = fieldStream, buffer = s.context.createBuffer(2, frames, s.rate);
    var l = buffer.getChannelData(0), r = buffer.getChannelData(1);
    for (var i = 0, j = ptr >>> 2; i < frames; i++) {
      l[i] = HEAPF32[j++];
      r[i] = HEAPF32[j++];
    }
    var entry = { buffer: buffer, offset: 0 };
    s.blocks.push(entry);
    s.schedule(entry);
  },
  FieldClose__deps: ['$fieldStream'],
  FieldClose: function (id) {
    var s = fieldStream;
    if (s.id !== id) return;
    s.master.disconnect();
    s.master = null;
    s.blocks = [];
    s.id = 0;
  }
});
