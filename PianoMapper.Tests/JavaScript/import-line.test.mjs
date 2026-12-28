import assert from "node:assert/strict";
import test from "node:test";

import { install, leaveOnPageHide } from "../../PianoMapper.Web/wwwroot/js/import-line.js";

const createPage = () => {
    const requests = [];
    const page = new EventTarget();
    page.document = { baseURI: "https://piano.example.com/app/" };
    page.fetch = async (address, options) => {
        requests.push({ address: String(address), ...options });
        throw new TypeError("offline");
    };
    install(page);
    return { page, requests, hide: () => page.dispatchEvent(new Event("pagehide")) };
};

test("a page that closes during an import gives its place back", () => {
    const { requests, hide } = createPage();
    leaveOnPageHide("api/score-images/line/1/leave");

    hide();
    hide();

    assert.equal(requests.length, 1);
    assert.equal(requests[0].address, "https://piano.example.com/app/api/score-images/line/1/leave");
    assert.equal(requests[0].method, "POST");
    // Without it the browser drops the request together with the page.
    assert.equal(requests[0].keepalive, true);
    // The page's own policy would make Firefox hide the origin, and the server then refuses the request.
    assert.equal(requests[0].referrerPolicy, "strict-origin");
});

test("a page without an import, or whose import is over, sends nothing", () => {
    const { requests, hide } = createPage();
    hide();

    leaveOnPageHide("api/score-images/line/1/leave");
    leaveOnPageHide(null);
    hide();

    assert.deepEqual(requests, []);
});
