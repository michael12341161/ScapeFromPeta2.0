mergeInto(LibraryManager.library, {
  GetWebGLStreamingAssetsBaseUrl: function () {
    var url = "";

    try {
      var scripts = document.getElementsByTagName("script");
      for (var i = 0; i < scripts.length; i++) {
        var scriptText = scripts[i].text || scripts[i].textContent || "";
        if (!scriptText) {
          continue;
        }

        var streamingMatch = scriptText.match(/streamingAssetsUrl:\s*"([^"]+)"/);
        if (!streamingMatch) {
          streamingMatch = scriptText.match(/streamingAssetsUrl"\s*:\s*"([^"]+)"/);
        }

        if (streamingMatch && streamingMatch[1]) {
          url = streamingMatch[1];
          break;
        }
      }

      if (!url && typeof Module !== "undefined" && Module && Module.streamingAssetsUrl) {
        url = Module.streamingAssetsUrl;
      } else if (typeof unityInstance !== "undefined" && unityInstance && unityInstance.Module && unityInstance.Module.streamingAssetsUrl) {
        url = unityInstance.Module.streamingAssetsUrl;
      } else if (typeof gameInstance !== "undefined" && gameInstance && gameInstance.Module && gameInstance.Module.streamingAssetsUrl) {
        url = gameInstance.Module.streamingAssetsUrl;
      }
    } catch (error) {
      url = "";
    }

    var length = lengthBytesUTF8(url) + 1;
    var buffer = _malloc(length);
    stringToUTF8(url, buffer, length);
    return buffer;
  }
});
