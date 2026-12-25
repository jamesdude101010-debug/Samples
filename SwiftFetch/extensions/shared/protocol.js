export const HOST_VERSION = "1.0";

export function message(type, fields = {}) {
  return { v: 1, id: crypto.randomUUID(), type, ...fields };
}

export function validateReply(reply) {
  return reply && reply.v === 1 && typeof reply.id === "string" && typeof reply.type === "string";
}

export function captureUrl(url) {
  return typeof url === "string" && /^(https?|ftp):\/\//i.test(url);
}
