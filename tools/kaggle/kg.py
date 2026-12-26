"""Run the kaggle CLI where the proxy adds the real token to each request's header.
The CLI's own token check sends the token in the request body, which the proxy cannot fill,
so it is skipped here; KAGGLE_USER names the account instead."""
import os, sys, contextlib, io
token = os.environ.pop("KAGGLE_API_TOKEN", "proxy-injected")
with contextlib.redirect_stdout(io.StringIO()):
    import kaggle            # tries to log in on import: with no token it sends nothing (with the placeholder it
                             # would send a login check that always fails, on every command)
os.environ["KAGGLE_API_TOKEN"] = token
from kaggle.api.kaggle_api_extended import KaggleApi
KaggleApi._introspect_token = lambda self, token: os.environ["KAGGLE_USER"]
kaggle.api.authenticate()
from kaggle.cli import main
sys.exit(main())
