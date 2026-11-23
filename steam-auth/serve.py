import os

from server import create_app


def main():
    from waitress import serve

    serve(
        create_app(),
        host=os.environ.get("BIND_ADDRESS", "0.0.0.0"),
        port=int(os.environ.get("PORT", 8080)),
        threads=4,
        connection_limit=64,
        max_request_header_size=16384,
        max_request_body_size=4096,
        channel_timeout=20,
        expose_tracebacks=False,
    )


if __name__ == "__main__":
    main()
