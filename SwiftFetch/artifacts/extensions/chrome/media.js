export function detectMedia(documentUrl, documentHtml) {
  const urls = new Set();
  const patterns = [
    /https?:\/\/[^"'<>\\s]+\.m3u8(?:\?[^"'<>\\s]*)?/gi,
    /https?:\/\/[^"'<>\\s]+\.mpd(?:\?[^"'<>\\s]*)?/gi,
    /https?:\/\/[^"'<>\\s]+\.(?:mp4|webm|mp3|ogg)(?:\?[^"'<>\\s]*)?/gi
  ];
  for (const pattern of patterns) {
    for (const match of documentHtml.matchAll(pattern)) urls.add(match[0]);
  }
  return [...urls].map((url) => ({
    url,
    kind: /\.m3u8(?:\?|$)/i.test(url) ? "hls" : /\.mpd(?:\?|$)/i.test(url) ? "dash" : "direct",
    pageUrl: documentUrl
  }));
}
