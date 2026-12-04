/**
 * @name 随版本固定备用音源
 * @version 1.1.0
 * @description LX Music Accessible 随版本交付并以 SHA-256 校验的备用解析源
 */
const API_URL = 'https://music-api.gdstudio.xyz/api.php';

// 上游接口目前只接受 netease；其余平台请求会被明确拒绝（"Value of `source` is not supported."）。
// 只声明上游真正能解析的平台，避免向用户承诺无法兑现的音质。
const MUSIC_QUALITY = {
  wy: ['128k', '320k', 'flac']
};

// 上游要求 br 为整数比特率，传入 '128k' 这类字符串会返回 422 校验错误。
const QUALITY_TO_BR = {
  '128k': 128,
  '320k': 320,
  'flac': 999
};

// 我们的源ID → 上游 source 取值
const SOURCE_MAP = {
  wy: 'netease'
};

lx.on(lx.EVENT_NAMES.request, function (request) {
  if (request.action !== 'musicUrl') return Promise.reject(new Error('unsupported action'));
  const music = request.info.musicInfo || {};
  const id = music.songmid || music.hash || music.id;
  const quality = request.info.type || '128k';
  const source = SOURCE_MAP[request.source];
  if (!source) {
    return Promise.reject(new Error('source not supported by upstream: ' + request.source));
  }
  const br = QUALITY_TO_BR[quality] || 128;
  const url = API_URL + '?types=url&source=' + encodeURIComponent(source)
    + '&id=' + encodeURIComponent(id) + '&br=' + encodeURIComponent(br);
  return new Promise(function (resolve, reject) {
    lx.request(url, { method: 'GET', timeout: 15000 }, function (error, response, body) {
      if (error) return reject(error);
      const result = body && body.url ? body.url : null;
      if (!result) return reject(new Error('no playable URL'));
      resolve(result);
    });
  });
});
